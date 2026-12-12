using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Repositories;

internal sealed class TransactionRepository(MoneyPennyDbContext db) : ITransactionRepository
{
    private IQueryable<Transaction> WithDetails => db.Transactions
        .Include(t => t.Account)
        .Include(t => t.Splits)
        .Include(t => t.Tags)
        .Include(t => t.ImportBatch)
        .AsSplitQuery();

    public Task<List<Transaction>> QueryAsync(int? accountId, DateRange range, CancellationToken ct = default) =>
        WithDetails
            .Where(t => accountId == null || t.AccountId == accountId)
            .Where(t => range.From == null || t.BookingDate >= range.From)
            .Where(t => range.To == null || t.BookingDate <= range.To)
            .ToListAsync(ct);

    public Task<List<Transaction>> GetRecentAsync(int count, CancellationToken ct = default) =>
        WithDetails.Where(t => !t.Account!.IsArchived).OrderByDescending(t => t.BookingDate).ThenByDescending(t => t.Id).Take(count).ToListAsync(ct);

    public Task<List<Transaction>> GetUncategorizedRegularAsync(CancellationToken ct = default) =>
        WithDetails
            .Where(t => t.Kind == TransactionKind.Regular && t.Splits.Any(s => s.CategoryId == null))
            .ToListAsync(ct);

    public Task<List<CashflowItem>> GetCashflowItemsAsync(DateRange range, CancellationToken ct = default) =>
        db.TransactionSplits
            .Join(db.Transactions, s => s.TransactionId, t => t.Id, (s, t) => new { Split = s, t.Kind, t.BookingDate, IsArchived = t.Account!.IsArchived })
            .Where(x => x.Kind == TransactionKind.Regular && !x.IsArchived)
            .Where(x => range.From == null || x.BookingDate >= range.From)
            .Where(x => range.To == null || x.BookingDate <= range.To)
            .Select(x => new CashflowItem(x.Split.Amount, x.Split.Category == null ? null : x.Split.Category.Direction))
            .ToListAsync(ct);

    public Task<List<ReportEntry>> GetReportEntriesAsync(DateRange range, CancellationToken ct = default) =>
        QueryReportEntriesAsync(range, includeArchived: false, ct);

    public Task<List<ReportEntry>> GetReportEntriesIncludingArchivedAsync(DateRange range, CancellationToken ct = default) =>
        QueryReportEntriesAsync(range, includeArchived: true, ct);

    private Task<List<ReportEntry>> QueryReportEntriesAsync(DateRange range, bool includeArchived, CancellationToken ct) =>
        db.TransactionSplits
            .Join(db.Transactions, s => s.TransactionId, t => t.Id, (s, t) => new { Split = s, Transaction = t })
            .Where(x => x.Transaction.Kind == TransactionKind.Regular && (includeArchived || !x.Transaction.Account!.IsArchived))
            .Where(x => range.From == null || x.Transaction.BookingDate >= range.From)
            .Where(x => range.To == null || x.Transaction.BookingDate <= range.To)
            .Select(x => new ReportEntry(x.Transaction.Id, x.Transaction.AccountId, x.Transaction.BookingDate, x.Split.Amount,
                x.Split.CategoryId, x.Transaction.Counterparty, x.Transaction.IsPending))
            .ToListAsync(ct);

    public async Task<Dictionary<int, IReadOnlyList<string>>> GetTagsByTransactionAsync(DateRange range, CancellationToken ct = default)
    {
        var rows = await db.Transactions
            .Where(t => range.From == null || t.BookingDate >= range.From)
            .Where(t => range.To == null || t.BookingDate <= range.To)
            .SelectMany(t => t.Tags, (t, tag) => new { t.Id, tag.Name })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(r => r.Name).ToList());
    }

    public async Task<List<ExcludedBooking>> GetExcludedBookingsAsync(DateRange range, CancellationToken ct = default)
    {
        var bookings = await db.Transactions
            // Nur Umbuchungen und Wertpapierhandel: Eine Wertentwicklung bewegt kein Geld zwischen Konten.
            .Where(t => (t.Kind == TransactionKind.Transfer || t.Kind == TransactionKind.SecurityTrade) && !t.Account!.IsArchived)
            .Where(t => range.From == null || t.BookingDate >= range.From)
            .Where(t => range.To == null || t.BookingDate <= range.To)
            .Select(t => new { t.Id, t.AccountId, t.BookingDate, t.Amount, t.Kind, t.Counterparty })
            .ToListAsync(ct);
        var partners = await LoadTransferPartnersAsync(range, ct);

        return bookings
            .Select(b => partners.TryGetValue(b.Id, out var partner)
                ? new ExcludedBooking(b.Id, b.AccountId, b.BookingDate, b.Amount, b.Kind, partner.AccountId, partner.IsArchived, b.Counterparty)
                : new ExcludedBooking(b.Id, b.AccountId, b.BookingDate, b.Amount, b.Kind, null, false, b.Counterparty))
            .ToList();
    }

    /// <summary>Gegenkonto je Buchung einer verknüpften Umbuchung (Schlüssel: Buchungs-Id).</summary>
    private async Task<Dictionary<int, (int AccountId, bool IsArchived)>> LoadTransferPartnersAsync(DateRange range, CancellationToken ct)
    {
        var transfers = await db.Transfers
            .Where(x => range.From == null || x.OutgoingTransaction!.BookingDate >= range.From || x.IncomingTransaction!.BookingDate >= range.From)
            .Where(x => range.To == null || x.OutgoingTransaction!.BookingDate <= range.To || x.IncomingTransaction!.BookingDate <= range.To)
            .Select(x => new
            {
                x.OutgoingTransactionId,
                OutgoingAccountId = x.OutgoingTransaction!.AccountId,
                OutgoingArchived = x.OutgoingTransaction.Account!.IsArchived,
                x.IncomingTransactionId,
                IncomingAccountId = x.IncomingTransaction!.AccountId,
                IncomingArchived = x.IncomingTransaction.Account!.IsArchived,
            })
            .ToListAsync(ct);

        var partners = new Dictionary<int, (int AccountId, bool IsArchived)>();
        foreach (var x in transfers)
        {
            partners[x.OutgoingTransactionId] = (x.IncomingAccountId, x.IncomingArchived);
            partners[x.IncomingTransactionId] = (x.OutgoingAccountId, x.OutgoingArchived);
        }
        return partners;
    }

    public async Task<DateOnly?> GetFirstBookingDateAsync(IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        var bookings = accountIds is null ? db.Transactions : db.Transactions.Where(t => accountIds.Contains(t.AccountId));
        return await bookings.AnyAsync(ct) ? await bookings.MinAsync(t => t.BookingDate, ct) : null;
    }

    public async Task<DateOnly?> GetFirstIncomeOrExpenseDateAsync(IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        var bookings = db.Transactions.Where(t => t.Kind == TransactionKind.Regular);
        if (accountIds is not null)
        {
            bookings = bookings.Where(t => accountIds.Contains(t.AccountId));
        }
        return await bookings.AnyAsync(ct) ? await bookings.MinAsync(t => t.BookingDate, ct) : null;
    }

    public Task<List<CashBookingCandidate>> GetUnlinkedCashBookingsAsync(int accountId, DateRange range, CancellationToken ct = default) =>
        InRange(accountId, range)
            .Where(t => !db.Transfers.Any(x => x.OutgoingTransactionId == t.Id || x.IncomingTransactionId == t.Id))
            .Where(t => !db.SecurityTransactions.Any(s => s.CashTransactionId == t.Id))
            .Select(t => new CashBookingCandidate(t.Id, t.BookingDate, t.Amount, t.ImportHash != null))
            .ToListAsync(ct);

    public Task<List<CashBookingCandidate>> GetUnimportedDepotBookingsAsync(int accountId, DateRange range, CancellationToken ct = default) =>
        InRange(accountId, range)
            .Where(t => t.ImportHash == null && db.SecurityTransactions.Any(s => s.CashTransactionId == t.Id))
            .Select(t => new CashBookingCandidate(t.Id, t.BookingDate, t.Amount, false))
            .ToListAsync(ct);

    public Task<List<CashBookingCandidate>> GetUnimportedTransferSidesAsync(int accountId, DateRange range, CancellationToken ct = default) =>
        InRange(accountId, range)
            .Where(t => t.ImportHash == null && !t.IsPending && t.Kind == TransactionKind.Transfer
                        && db.Transfers.Any(x => x.OutgoingTransactionId == t.Id || x.IncomingTransactionId == t.Id))
            .Select(t => new CashBookingCandidate(t.Id, t.BookingDate, t.Amount, false))
            .ToListAsync(ct);

    private IQueryable<Transaction> InRange(int accountId, DateRange range) =>
        db.Transactions
            .Where(t => t.AccountId == accountId)
            .Where(t => range.From == null || t.BookingDate >= range.From)
            .Where(t => range.To == null || t.BookingDate <= range.To);

    public Task<Transaction?> FindAsync(int id, CancellationToken ct = default) =>
        WithDetails.FirstOrDefaultAsync(t => t.Id == id, ct);

    public Task<Transfer?> FindTransferByTransactionAsync(int transactionId, CancellationToken ct = default) =>
        db.Transfers
            .Include(x => x.OutgoingTransaction).ThenInclude(t => t!.Splits)
            .Include(x => x.IncomingTransaction).ThenInclude(t => t!.Splits)
            .FirstOrDefaultAsync(x => x.OutgoingTransactionId == transactionId || x.IncomingTransactionId == transactionId, ct);

    /// <summary>Ohne Vormerkungen: Sie sind keine Dubletten einer Bankbuchung, sondern werden von ihr gebucht.</summary>
    public Task<List<ExistingBooking>> GetExistingBookingsAsync(int accountId, CancellationToken ct = default) =>
        db.Transactions.Where(t => t.AccountId == accountId && !t.IsPending)
            .Select(t => new ExistingBooking(t.ImportHash, t.BookingDate, t.Amount, t.Counterparty))
            .ToListAsync(ct);

    public Task<List<Transaction>> GetReceiptCandidatesAsync(decimal minAmount, decimal maxAmount, DateOnly from, DateOnly to,
        CancellationToken ct = default) =>
        db.Transactions.Include(t => t.Account)
            .Where(t => t.Kind == TransactionKind.Regular && t.Amount >= minAmount && t.Amount <= maxAmount)
            .Where(t => t.BookingDate >= from && t.BookingDate <= to)
            .Where(t => !db.Receipts.Any(r => r.TransactionId == t.Id))
            .ToListAsync(ct);

    public Task<List<PendingCandidate>> GetPendingCandidatesAsync(int accountId, CancellationToken ct = default) =>
        db.Transactions.Where(t => t.AccountId == accountId && t.IsPending)
            .Select(t => new PendingCandidate(t.Id, t.BookingDate, t.Amount, t.Counterparty))
            .ToListAsync(ct);

    public async Task<List<BookingFact>> GetBookingFactsAsync(CancellationToken ct = default)
    {
        var rows = await db.Transactions.Where(t => t.Kind == TransactionKind.Regular && !t.IsPending)
            .Select(t => new { t.Id, t.AccountId, t.BookingDate, t.Amount, t.Counterparty, t.BookingText })
            .ToListAsync(ct);
        return rows.Select(r => new BookingFact(r.Id, r.AccountId, r.BookingDate, r.Amount, r.Counterparty,
            UnusualBookingDetector.IsDirectDebit(r.BookingText))).ToList();
    }

    public async Task<List<CategorizedBooking>> GetCategorizedBookingsAsync(CancellationToken ct = default)
    {
        var rows = await db.Transactions
            .Where(t => t.Kind == TransactionKind.Regular && !t.IsPending && t.Splits.Count == 1 && t.Splits.Any(s => s.CategoryId != null))
            .Select(t => new
            {
                t.BookingDate, t.Amount, t.Counterparty, t.CounterpartyIban, t.Purpose, t.BookingText,
                CategoryId = t.Splits.Select(s => s.CategoryId).First(),
            })
            .ToListAsync(ct);
        return rows.Select(r => new CategorizedBooking(r.BookingDate, r.Amount, r.Counterparty, r.CounterpartyIban, r.Purpose,
            r.BookingText, r.CategoryId!.Value)).ToList();
    }

    public async Task<List<string>> GetAllTextsAsync(CancellationToken ct = default)
    {
        var rows = await db.Transactions.Select(t => new { t.Counterparty, t.Purpose, t.Notes }).ToListAsync(ct);
        return rows.SelectMany(r => new[] { r.Counterparty, r.Purpose, r.Notes ?? "" }).Where(s => s.Length > 0).ToList();
    }

    public Task<List<string>> GetCounterpartiesByFrequencyAsync(CancellationToken ct = default) =>
        db.Transactions.Where(t => t.Counterparty != "")
            .GroupBy(t => t.Counterparty)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => g.Key)
            .ToListAsync(ct);

    public Task<List<TransferCandidate>> GetUnlinkedTransferCandidatesAsync(int excludeAccountId, DateRange range, CancellationToken ct = default) =>
        db.Transactions
            .Where(t => t.AccountId != excludeAccountId && t.Kind != TransactionKind.SecurityTrade && t.Kind != TransactionKind.Valuation
                        && !t.IsPending)
            .Where(t => range.From == null || t.BookingDate >= range.From)
            .Where(t => range.To == null || t.BookingDate <= range.To)
            .Where(t => !db.Transfers.Any(x => x.OutgoingTransactionId == t.Id || x.IncomingTransactionId == t.Id))
            .Select(t => new TransferCandidate(t.Id, t.AccountId, t.BookingDate, t.Amount))
            .ToListAsync(ct);

    public Task<List<Transaction>> GetManyAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default) =>
        db.Transactions.Include(t => t.Splits).Include(t => t.Tags).Where(t => ids.Contains(t.Id)).ToListAsync(ct);

    public void Add(Transaction transaction) => db.Transactions.Add(transaction);

    public void Remove(Transaction transaction) => db.Transactions.Remove(transaction);

    public void AddTransfer(Transfer transfer) => db.Transfers.Add(transfer);

    public void RemoveTransfer(Transfer transfer) => db.Transfers.Remove(transfer);
}
