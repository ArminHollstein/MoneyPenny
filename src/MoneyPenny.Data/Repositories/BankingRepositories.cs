using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Repositories;

internal sealed class BankRepository(MoneyPennyDbContext db) : IBankRepository
{
    public Task<List<Bank>> GetAllAsync(CancellationToken ct = default) =>
        db.Banks.OrderBy(b => b.Name).ToListAsync(ct);

    public Task<Bank?> FindAsync(int id, CancellationToken ct = default) =>
        db.Banks.FirstOrDefaultAsync(b => b.Id == id, ct);

    public async Task<bool> IsInUseAsync(int id, CancellationToken ct = default) =>
        await db.Accounts.AnyAsync(a => a.BankId == id, ct) || await db.Depots.AnyAsync(d => d.BankId == id, ct);

    public void Add(Bank bank) => db.Banks.Add(bank);

    public void Remove(Bank bank) => db.Banks.Remove(bank);
}

internal sealed class AccountRepository(MoneyPennyDbContext db) : IAccountRepository
{
    public Task<List<Account>> GetAllAsync(bool includeArchived, CancellationToken ct = default) =>
        db.Accounts.Include(a => a.Bank)
            .Where(a => includeArchived || !a.IsArchived)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Type).ThenBy(a => a.Name)
            .ToListAsync(ct);

    public Task<Account?> FindAsync(int id, CancellationToken ct = default) =>
        db.Accounts.Include(a => a.Bank).FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<bool> HasTransactionsAsync(int id, CancellationToken ct = default) =>
        db.Transactions.AnyAsync(t => t.AccountId == id, ct);

    public Task<bool> IsSettlementAccountAsync(int id, CancellationToken ct = default) =>
        db.Depots.AnyAsync(d => d.SettlementAccountId == id, ct);

    public Task<List<BalanceEntry>> GetBalanceEntriesAsync(int accountId, CancellationToken ct = default) =>
        db.Transactions.Where(t => t.AccountId == accountId)
            .Select(t => new BalanceEntry(t.Id, t.BookingDate, t.Amount, t.IsPending))
            .ToListAsync(ct);

    public async Task<Dictionary<int, DateOnly>> GetLastImportedBookingDatesAsync(CancellationToken ct = default)
    {
        // Nur Zeilen aus einer Datei (mit Fingerabdruck) – vom Import angelegte Gegenbuchungen auf anderen Konten zählen nicht.
        var dates = await db.Transactions.Where(t => t.ImportBatchId != null && t.ImportHash != null)
            .GroupBy(t => t.AccountId)
            .Select(g => new { AccountId = g.Key, Date = g.Max(t => t.BookingDate) })
            .ToListAsync(ct);
        return dates.ToDictionary(x => x.AccountId, x => x.Date);
    }

    public Task<Dictionary<int, decimal>> GetBalanceSumsAsync(CancellationToken ct = default) =>
        SumsAsync(db.Transactions, ct);

    public Task<Dictionary<int, decimal>> GetPendingSumsAsync(CancellationToken ct = default) =>
        SumsAsync(db.Transactions.Where(t => t.IsPending), ct);

    private async Task<Dictionary<int, decimal>> SumsAsync(IQueryable<Transaction> transactions, CancellationToken ct)
    {
        var sums = await transactions
            .Join(db.Accounts, t => t.AccountId, a => a.Id, (t, a) => new { t.AccountId, t.BookingDate, t.Amount, a.OpeningDate })
            .Where(x => x.BookingDate >= x.OpeningDate)
            .GroupBy(x => x.AccountId)
            .Select(g => new { AccountId = g.Key, Sum = g.Sum(x => x.Amount) })
            .ToListAsync(ct);
        return sums.ToDictionary(x => x.AccountId, x => x.Sum);
    }

    public async Task<Dictionary<int, List<BalanceEntry>>> GetAllBalanceEntriesAsync(CancellationToken ct = default)
    {
        var rows = await db.Transactions.Select(t => new { t.AccountId, Entry = new BalanceEntry(t.Id, t.BookingDate, t.Amount, t.IsPending) }).ToListAsync(ct);
        return rows.GroupBy(r => r.AccountId).ToDictionary(g => g.Key, g => g.Select(r => r.Entry).ToList());
    }

    public void Add(Account account) => db.Accounts.Add(account);

    public void Remove(Account account) => db.Accounts.Remove(account);
}

internal sealed class BalanceCheckpointRepository(MoneyPennyDbContext db) : IBalanceCheckpointRepository
{
    public Task<List<BalanceCheckpoint>> GetForAccountAsync(int accountId, CancellationToken ct = default) =>
        db.BalanceCheckpoints.Where(c => c.AccountId == accountId).ToListAsync(ct);

    public async Task<Dictionary<int, BalanceCheckpoint>> GetLatestPerAccountAsync(CancellationToken ct = default)
    {
        var all = await db.BalanceCheckpoints.ToListAsync(ct);
        return all.GroupBy(c => c.AccountId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).First());
    }

    public Task<BalanceCheckpoint?> FindAsync(int id, CancellationToken ct = default) =>
        db.BalanceCheckpoints.FirstOrDefaultAsync(c => c.Id == id, ct);

    public void Add(BalanceCheckpoint checkpoint) => db.BalanceCheckpoints.Add(checkpoint);

    public void Remove(BalanceCheckpoint checkpoint) => db.BalanceCheckpoints.Remove(checkpoint);
}
