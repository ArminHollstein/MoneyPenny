namespace MoneyPenny.Domain.Banking;

/// <summary>Minimale Sicht auf eine Buchung für Saldoberechnungen.</summary>
public readonly record struct BalanceEntry(int TransactionId, DateOnly BookingDate, decimal Amount, bool IsPending = false);

public readonly record struct RunningBalance(int TransactionId, decimal Balance);

public readonly record struct ReconciliationResult(DateOnly Date, decimal StatementBalance, decimal CalculatedBalance)
{
    public decimal Difference => CalculatedBalance - StatementBalance;
    public bool IsBalanced => Difference == 0;
}

/// <summary>
/// Saldo = Anfangssaldo + alle Buchungen ab dem Anfangsdatum.
/// Buchungen vor dem Anfangsdatum sind im Anfangssaldo bereits enthalten und zählen nicht doppelt.
/// Vormerkungen zählen mit, außer mit <c>includePending: false</c> – der Abgleich mit dem Kontoauszug rechnet immer
/// ohne sie, die Bank kennt sie dort noch nicht.
/// </summary>
public static class BalanceCalculator
{
    public static decimal BalanceAt(Account account, IEnumerable<BalanceEntry> entries, DateOnly? date = null,
        bool includePending = true) =>
        account.OpeningBalance + entries
            .Where(e => includePending || !e.IsPending)
            .Where(e => !account.IsBeforeOpening(e.BookingDate) && (date is null || e.BookingDate <= date))
            .Sum(e => e.Amount);

    /// <summary>Laufender Saldo nach jeder Buchung, sortiert nach Buchungsdatum und Erfassungsreihenfolge.</summary>
    public static IReadOnlyList<RunningBalance> RunningBalances(Account account, IEnumerable<BalanceEntry> entries)
    {
        var balance = account.OpeningBalance;
        var result = new List<RunningBalance>();
        foreach (var entry in entries.Where(e => !account.IsBeforeOpening(e.BookingDate))
                     .OrderBy(e => e.BookingDate).ThenBy(e => e.TransactionId))
        {
            balance += entry.Amount;
            result.Add(new RunningBalance(entry.TransactionId, balance));
        }
        return result;
    }

    public static ReconciliationResult Reconcile(Account account, IEnumerable<BalanceEntry> entries, BalanceCheckpoint checkpoint) =>
        new(checkpoint.Date, checkpoint.StatementBalance, BalanceAt(account, entries, checkpoint.Date, includePending: false));
}
