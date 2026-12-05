using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Ein Konto, dessen Geld im laufenden Monat verfügbar ist (Girokonto), mit Saldo vor Monatsbeginn und heute.</summary>
public sealed record AvailableMoneyAccount(int Id, string Name, decimal StartBalance, decimal CurrentBalance);

/// <summary>
/// Was seit Monatsbeginn aus dem Startsaldo geworden ist: Start + Einnahmen − Ausgaben − zurückgelegt − Wertpapiere = jetzt.
/// </summary>
/// <param name="SetAside">Umbuchungen auf andere eigene Konten minus Umbuchungen von dort; negativ, wenn mehr zurückkam.</param>
/// <param name="Securities">Wertpapierkäufe minus -verkäufe über die Konten; negativ bei überwiegenden Verkäufen.</param>
public sealed record AvailableMoney(
    IReadOnlyList<AvailableMoneyAccount> Accounts,
    decimal Start,
    decimal Income,
    decimal Expenses,
    decimal SetAside,
    decimal Securities,
    decimal Current)
{
    /// <summary>0, wenn jede Bewegung seit Monatsbeginn erfasst ist; sonst der Rest, den die Rechnung nicht erklärt.</summary>
    public decimal Difference => Start + Income - Expenses - SetAside - Securities - Current;

    /// <summary>Ausgaben im Verhältnis zu Start + Einnahmen; <c>null</c>, wenn dort nichts (oder ein Minus) steht.</summary>
    public decimal? SpentShare => Start + Income > 0 ? Math.Round(Expenses / (Start + Income), 4) : null;
}

/// <summary>
/// Berechnet <see cref="AvailableMoney"/> für eine Gruppe von Konten. Einnahmen und Ausgaben nach denselben Regeln wie
/// <see cref="CashflowCalculator"/> (Erstattungen mindern Ausgaben); Umbuchungen zwischen den Konten der Gruppe heben sich auf
/// (<see cref="ExcludedBookings"/>).
/// </summary>
public static class AvailableMoneyCalculator
{
    /// <param name="entries">Buchungsteile regulärer Buchungen seit Monatsbeginn; andere Konten werden ignoriert.</param>
    /// <param name="excluded">Umbuchungen und Wertpapierhandel seit Monatsbeginn; andere Konten werden ignoriert.</param>
    public static AvailableMoney Calculate(IReadOnlyList<AvailableMoneyAccount> accounts, IEnumerable<ReportEntry> entries,
        IEnumerable<ExcludedBooking> excluded, CategoryClassifier classifier)
    {
        var ids = accounts.Select(a => a.Id).ToHashSet();
        var cashflow = CashflowCalculator.Summarize(entries.Where(e => ids.Contains(e.AccountId)).Select(classifier.ToCashflowItem));
        var other = ExcludedBookings.Summarize(excluded, ids);

        return new AvailableMoney(
            accounts,
            Start: accounts.Sum(a => a.StartBalance),
            Income: cashflow.Income,
            Expenses: cashflow.Expenses,
            SetAside: other.TransfersOut.Amount - other.TransfersIn.Amount,
            Securities: other.Purchases.Amount - other.Sales.Amount,
            Current: accounts.Sum(a => a.CurrentBalance));
    }
}
