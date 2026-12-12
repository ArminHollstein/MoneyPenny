using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Application.Banking;

public sealed record AccountDraft(
    int? Id,
    string Name,
    int? BankId,
    AccountType Type,
    string? Iban,
    string Currency,
    decimal OpeningBalance,
    DateOnly OpeningDate,
    decimal? InterestRate,
    DateOnly? MaturityDate,
    string? Color,
    string? Notes,
    string? ContractNumber = null);

/// <param name="Balance">Kontostand einschließlich Vormerkungen – sie sind bezahlt, nur von der Bank noch nicht verarbeitet.</param>
public sealed record AccountSummary(Account Account, decimal Balance, ReconciliationResult? LastReconciliation)
{
    /// <summary>Summe der Vormerkungen (Ausgaben negativ), in <see cref="Balance"/> enthalten; 0, wenn es keine gibt.</summary>
    public decimal PendingAmount { get; init; }

    /// <summary>Stand ohne Vormerkungen, wie ihn der Kontoauszug der Bank zeigt.</summary>
    public decimal BookedBalance => Balance - PendingAmount;

    /// <summary>Jüngste importierte Buchung; <c>null</c>, wenn für das Konto noch nichts importiert wurde.</summary>
    public DateOnly? ImportedUntil { get; init; }
}

/// <summary>Gespeicherte Buchungen eines Kontos, die vor seinem Anfangsdatum liegen und deshalb nicht zum Kontostand zählen.</summary>
public sealed record BeforeOpeningHint(int AccountId, string AccountName, DateOnly OpeningDate, DateOnly EarliestDate,
    IReadOnlyList<int> TransactionIds);

public sealed record CheckpointSummary(BalanceCheckpoint Checkpoint, ReconciliationResult Reconciliation);

public sealed class AccountService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<AccountSummary>> GetSummariesAsync(bool includeArchived, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var accounts = await uow.Accounts.GetAllAsync(includeArchived, ct);
        var sums = await uow.Accounts.GetBalanceSumsAsync(ct);
        var pending = await uow.Accounts.GetPendingSumsAsync(ct);
        var checkpoints = await uow.Checkpoints.GetLatestPerAccountAsync(ct);
        var importedUntil = await uow.Accounts.GetLastImportedBookingDatesAsync(ct);

        var result = new List<AccountSummary>();
        foreach (var account in accounts)
        {
            ReconciliationResult? reconciliation = null;
            if (checkpoints.TryGetValue(account.Id, out var checkpoint))
            {
                var entries = await uow.Accounts.GetBalanceEntriesAsync(account.Id, ct);
                reconciliation = BalanceCalculator.Reconcile(account, entries, checkpoint);
            }
            result.Add(new AccountSummary(account, account.OpeningBalance + sums.GetValueOrDefault(account.Id), reconciliation)
            {
                ImportedUntil = importedUntil.TryGetValue(account.Id, out var date) ? date : null,
                PendingAmount = pending.GetValueOrDefault(account.Id),
            });
        }
        return result;
    }

    public async Task<IReadOnlyList<Account>> GetAllAsync(bool includeArchived, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Accounts.GetAllAsync(includeArchived, ct);
    }

    public async Task<Account?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Accounts.FindAsync(id, ct);
    }

    public async Task<int> SaveAsync(AccountDraft draft, CancellationToken ct = default)
    {
        var iban = NormalizeIban(draft.Iban);
        Validate(draft);

        await using var uow = uowFactory.Create();
        var account = draft.Id is { } id
            ? await uow.Accounts.FindAsync(id, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.")
            : new Account { SortOrder = int.MaxValue };

        account.Name = draft.Name.Trim();
        account.BankId = draft.BankId;
        account.Type = draft.Type;
        account.Iban = iban;
        account.Currency = draft.Currency.Trim().ToUpperInvariant();
        account.OpeningBalance = draft.OpeningBalance;
        account.OpeningDate = draft.OpeningDate;
        account.InterestRate = draft.Type.HasInterest() ? draft.InterestRate : null;
        account.MaturityDate = draft.Type.HasMaturity() ? draft.MaturityDate : null;
        account.Color = draft.Color;
        account.Notes = string.IsNullOrWhiteSpace(draft.Notes) ? null : draft.Notes.Trim();
        account.ContractNumber = draft.Type.IsPension() && !string.IsNullOrWhiteSpace(draft.ContractNumber) ? draft.ContractNumber.Trim() : null;

        if (draft.Id is null)
        {
            uow.Accounts.Add(account);
        }
        await uow.SaveChangesAsync(ct);
        return account.Id;
    }

    public async Task SetArchivedAsync(int id, bool archived, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(id, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.");
        account.IsArchived = archived;
        await uow.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(id, ct);
        if (account is null)
        {
            return;
        }
        if (await uow.Accounts.HasTransactionsAsync(id, ct))
        {
            throw new DomainException($"„{account.Name}“ enthält Buchungen. Archiviere das Konto stattdessen.");
        }
        if (await uow.Accounts.IsSettlementAccountAsync(id, ct))
        {
            throw new DomainException($"„{account.Name}“ ist Verrechnungskonto eines Depots.");
        }

        uow.Accounts.Remove(account);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Welche der Buchungen vor dem Anfangsdatum ihres Kontos liegen – je Konto zusammengefasst.</summary>
    public async Task<IReadOnlyList<BeforeOpeningHint>> FindBeforeOpeningAsync(IReadOnlyCollection<int> transactionIds,
        CancellationToken ct = default)
    {
        if (transactionIds.Count == 0)
        {
            return [];
        }
        await using var uow = uowFactory.Create();
        var hints = new List<BeforeOpeningHint>();
        foreach (var group in (await uow.Transactions.GetManyAsync(transactionIds, ct)).GroupBy(t => t.AccountId))
        {
            if (await uow.Accounts.FindAsync(group.Key, ct) is not { } account)
            {
                continue;
            }
            var before = group.Where(t => account.IsBeforeOpening(t.BookingDate)).ToList();
            if (before.Count > 0)
            {
                hints.Add(new BeforeOpeningHint(account.Id, account.Name, account.OpeningDate, before.Min(t => t.BookingDate),
                    before.Select(t => t.Id).ToList()));
            }
        }
        return hints;
    }

    /// <summary>
    /// Zieht das Anfangsdatum vor, sodass <paramref name="countedTransactionIds"/> zum Kontostand zählen. Andere Buchungen in der
    /// Lücke waren schon im Anfangssaldo enthalten; er wird um sie bereinigt, damit sie nicht doppelt zählen.
    /// </summary>
    public async Task MoveOpeningDateAsync(int accountId, DateOnly newDate, IReadOnlyCollection<int> countedTransactionIds,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(accountId, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.");
        var includedInGap = (await uow.Accounts.GetBalanceEntriesAsync(accountId, ct))
            .Where(e => e.BookingDate >= newDate && account.IsBeforeOpening(e.BookingDate) && !countedTransactionIds.Contains(e.TransactionId))
            .Sum(e => e.Amount);
        account.MoveOpeningDate(newDate, includedInGap);
        await uow.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CheckpointSummary>> GetCheckpointsAsync(int accountId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(accountId, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.");
        var entries = await uow.Accounts.GetBalanceEntriesAsync(accountId, ct);
        var checkpoints = await uow.Checkpoints.GetForAccountAsync(accountId, ct);
        return checkpoints
            .OrderByDescending(c => c.Date)
            .Select(c => new CheckpointSummary(c, BalanceCalculator.Reconcile(account, entries, c)))
            .ToList();
    }

    public async Task<ReconciliationResult> AddCheckpointAsync(int accountId, DateOnly date, decimal statementBalance,
        string? note, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(accountId, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.");
        if (date < account.OpeningDate)
        {
            throw new DomainException("Der Abgleich darf nicht vor dem Anfangsdatum des Kontos liegen.");
        }

        var checkpoint = new BalanceCheckpoint
        {
            AccountId = accountId,
            Date = date,
            StatementBalance = statementBalance,
            Source = CheckpointSource.Manual,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };
        uow.Checkpoints.Add(checkpoint);
        await uow.SaveChangesAsync(ct);

        var entries = await uow.Accounts.GetBalanceEntriesAsync(accountId, ct);
        return BalanceCalculator.Reconcile(account, entries, checkpoint);
    }

    public async Task DeleteCheckpointAsync(int checkpointId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Checkpoints.FindAsync(checkpointId, ct) is { } checkpoint)
        {
            uow.Checkpoints.Remove(checkpoint);
            await uow.SaveChangesAsync(ct);
        }
    }

    private static string? NormalizeIban(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            return null;
        }
        return Iban.TryNormalize(iban, out var normalized)
            ? normalized
            : throw new DomainException("Die IBAN ist ungültig (Prüfziffer stimmt nicht).");
    }

    private static void Validate(AccountDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException("Bitte einen Kontonamen angeben.");
        }
        if (draft.Type.RequiresBank() && draft.BankId is null)
        {
            throw new DomainException("Bitte eine Bank auswählen.");
        }
        if (draft.Currency.Trim().Length != 3)
        {
            throw new DomainException("Die Währung muss ein dreistelliger ISO-Code sein (z. B. EUR).");
        }
    }
}
