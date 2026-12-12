using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Banking;

/// <summary>Eine erfasste Standmitteilung mit der Wertentwicklung, die sich daraus ergibt.</summary>
public sealed record PensionStatementView(int CheckpointId, DateOnly Date, decimal Value, decimal Valuation);

/// <summary>
/// Standmitteilungen von Vorsorgeverträgen (Direktversicherung, Riester, Kapitallebensversicherung). Jede Mitteilung ist ein
/// Abgleich (<see cref="BalanceCheckpoint"/>); die Differenz zum bisherigen Stand steht als Buchung der Art
/// <see cref="TransactionKind.Valuation"/> auf dem Konto. Nach jeder Änderung werden alle Wertentwicklungen des Kontos neu
/// berechnet (<see cref="PensionStatements"/>).
/// </summary>
public sealed class PensionService(IUnitOfWorkFactory uowFactory)
{
    public const string Counterparty = "Standmitteilung";
    public const string CheckpointNote = "Standmitteilung";

    public async Task<IReadOnlyList<PensionStatementView>> GetStatementsAsync(int accountId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var checkpoints = await uow.Checkpoints.GetForAccountAsync(accountId, ct);
        var valuations = (await uow.Transactions.QueryAsync(accountId, DateRange.All, ct))
            .Where(t => t.Kind == TransactionKind.Valuation)
            .GroupBy(t => t.BookingDate)
            .ToDictionary(g => g.Key, g => g.Sum(t => t.Amount));
        return checkpoints
            .OrderByDescending(c => c.Date)
            .Select(c => new PensionStatementView(c.Id, c.Date, c.StatementBalance, valuations.GetValueOrDefault(c.Date)))
            .ToList();
    }

    /// <summary>
    /// Erfasst den Stand laut Standmitteilung; eine Mitteilung vom selben Tag wird ersetzt. Liefert die Wertentwicklung zu
    /// diesem Tag.
    /// </summary>
    public async Task<decimal> RecordStatementAsync(int accountId, DateOnly date, decimal value, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await FindPensionAsync(uow, accountId, ct);
        if (date < account.OpeningDate)
        {
            throw new DomainException($"Die Standmitteilung darf nicht vor dem Vertragsbeginn ({account.OpeningDate:dd.MM.yyyy}) liegen.");
        }
        if (value < 0)
        {
            throw new DomainException("Der Wert laut Standmitteilung kann nicht negativ sein.");
        }

        var checkpoints = await uow.Checkpoints.GetForAccountAsync(accountId, ct);
        foreach (var sameDay in checkpoints.Where(c => c.Date == date))
        {
            uow.Checkpoints.Remove(sameDay);
        }
        uow.Checkpoints.Add(new BalanceCheckpoint
        {
            AccountId = accountId, Date = date, StatementBalance = value, Source = CheckpointSource.Manual, Note = CheckpointNote,
        });
        var statements = checkpoints.Where(c => c.Date != date).Select(c => new PensionStatement(c.Date, c.StatementBalance))
            .Append(new PensionStatement(date, value));
        var valuations = await ReplaceValuationsAsync(uow, account, statements, ct);
        await uow.SaveChangesAsync(ct);
        return valuations.Where(v => v.Date == date).Sum(v => v.Amount);
    }

    /// <summary>Entfernt eine Standmitteilung; die übrigen Wertentwicklungen werden neu berechnet.</summary>
    public async Task DeleteStatementAsync(int checkpointId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Checkpoints.FindAsync(checkpointId, ct) is not { } removed)
        {
            return;
        }
        var account = await FindPensionAsync(uow, removed.AccountId, ct);
        uow.Checkpoints.Remove(removed);
        var statements = (await uow.Checkpoints.GetForAccountAsync(account.Id, ct))
            .Where(c => c.Id != removed.Id)
            .Select(c => new PensionStatement(c.Date, c.StatementBalance));
        await ReplaceValuationsAsync(uow, account, statements, ct);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Berechnet die Wertentwicklungen der Vorsorgekonten unter <paramref name="accountIds"/> neu – nach Änderungen an ihren
    /// Beiträgen. Erst aufrufen, wenn die Änderungen gespeichert sind; liefert <c>true</c>, wenn danach erneut zu speichern ist.
    /// </summary>
    internal static async Task<bool> RefreshValuationsAsync(IUnitOfWork uow, IEnumerable<int> accountIds, CancellationToken ct)
    {
        var refreshed = false;
        foreach (var accountId in accountIds.Distinct())
        {
            if (await uow.Accounts.FindAsync(accountId, ct) is not { } account || !account.Type.IsPension())
            {
                continue;
            }
            var checkpoints = await uow.Checkpoints.GetForAccountAsync(accountId, ct);
            await ReplaceValuationsAsync(uow, account, checkpoints.Select(c => new PensionStatement(c.Date, c.StatementBalance)), ct);
            refreshed = true;
        }
        return refreshed;
    }

    /// <summary>
    /// Ersetzt alle Wertentwicklungen des Kontos durch die neu berechneten. Für spätere Schritte (Beiträge nachträglich
    /// zugeordnet) ebenso nutzbar.
    /// </summary>
    internal static async Task<IReadOnlyList<PensionValuation>> ReplaceValuationsAsync(IUnitOfWork uow, Account account,
        IEnumerable<PensionStatement> statements, CancellationToken ct)
    {
        var transactions = await uow.Transactions.QueryAsync(account.Id, DateRange.All, ct);
        foreach (var old in transactions.Where(t => t.Kind == TransactionKind.Valuation))
        {
            uow.Transactions.Remove(old);
        }
        var others = transactions.Where(t => t.Kind != TransactionKind.Valuation)
            .Select(t => new BalanceEntry(t.Id, t.BookingDate, t.Amount, t.IsPending));
        var valuations = PensionStatements.Valuations(account, others, statements);
        foreach (var valuation in valuations)
        {
            uow.Transactions.Add(Transaction.Create(account.Id, valuation.Date, valuation.Amount, Counterparty,
                $"Wertentwicklung laut Standmitteilung vom {valuation.Date:dd.MM.yyyy}", kind: TransactionKind.Valuation));
        }
        return valuations;
    }

    private static async Task<Account> FindPensionAsync(IUnitOfWork uow, int accountId, CancellationToken ct)
    {
        var account = await uow.Accounts.FindAsync(accountId, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.");
        return account.Type.IsPension()
            ? account
            : throw new DomainException("Standmitteilungen gibt es nur für Verträge der Altersvorsorge.");
    }
}
