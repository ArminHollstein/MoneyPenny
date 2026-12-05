namespace MoneyPenny.Domain.Investments;

/// <param name="Total">Rendite über den ganzen Zeitraum, z. B. 0,12 = 12 %.</param>
/// <param name="Annualized">Pro Jahr; nur ab einem Jahr Laufzeit, kürzere Zeiträume würden hochgerechnet übertrieben wirken.</param>
/// <param name="Days">Tage vom ersten investierten Tag bis zum Ende.</param>
public sealed record TimeWeightedReturnResult(decimal Total, decimal? Annualized, int Days);

/// <summary>
/// Zeitgewichtete Rendite (TWR): misst nur die Wertentwicklung der Anlagen, unabhängig davon, wann wie viel eingezahlt wurde –
/// vergleichbar mit einem Index oder Fonds. Das Depot wird an jedem Tag mit Ein- oder Auszahlung bewertet; die Teilrenditen
/// dazwischen werden verkettet. Dividenden (netto) zählen als Ertrag, Depotgebühren und Steuern als Kosten.
/// Einzahlungen gelten am Ende ihres Tages, ihre Kaufkosten mindern so die Rendite der folgenden Teilperiode.
/// </summary>
public static class TimeWeightedReturn
{
    /// <summary>Ein Kurs darf höchstens so alt sein (Wochenenden, Feiertage); sonst gilt die Kurshistorie als lückenhaft.</summary>
    public const int MaxPriceAgeDays = 10;

    /// <summary>
    /// TWR von Beginn <paramref name="from"/> bis Ende <paramref name="to"/>; <c>null</c>, wenn im Zeitraum nichts investiert war
    /// oder an einem Bewertungstag für eine gehaltene Position kein aktueller Kurs vorliegt.
    /// </summary>
    public static TimeWeightedReturnResult? Calculate(IReadOnlyCollection<SecurityTransaction> transactions, PriceHistory prices,
        DateOnly from, DateOnly to)
    {
        var start = from.AddDays(-1);
        var inPeriod = transactions.Where(t => t.Date > start && t.Date <= to).ToList();
        var days = inPeriod.Select(t => t.Date).Append(to).Distinct().Order().ToList();
        if (days.Prepend(start).Any(day => !HasCurrentPrices(transactions, prices, day)))
        {
            return null;
        }

        var factor = 1m;
        var previous = DepotHistory.ValueAt(transactions, prices, start).MarketValue;
        DateOnly? investedSince = previous > 0 ? start : null;
        foreach (var day in days)
        {
            var onDay = inPeriod.Where(t => t.Date == day).ToList();
            var value = DepotHistory.ValueAt(transactions, prices, day).MarketValue;
            if (previous > 0)
            {
                var contribution = DepotHistory.NetInvested(onDay, day.AddDays(-1), day);
                factor *= (value - contribution + onDay.Sum(Income)) / previous;
            }
            else if (value > 0)
            {
                investedSince ??= day;
            }
            previous = value;
        }

        if (investedSince is not { } since || to.DayNumber - since.DayNumber < 1)
        {
            return null;
        }
        var length = to.DayNumber - since.DayNumber;
        decimal? annualized = length >= 365 && factor > 0
            ? (decimal)Math.Round(Math.Pow((double)factor, 365.0 / length) - 1, 6)
            : null;
        return new TimeWeightedReturnResult(Math.Round(factor - 1, 6), annualized, length);
    }

    /// <summary>Was nicht als Ein-/Auszahlung ins Depot zählt, aber zum Ergebnis gehört (aus Sicht des Anlegers).</summary>
    private static decimal Income(SecurityTransaction t) => t.Type switch
    {
        SecurityTransactionType.Dividend => t.Amount - t.Taxes,
        SecurityTransactionType.Fee or SecurityTransactionType.Tax => -t.Amount,
        SecurityTransactionType.AdvanceLumpSum => -t.Taxes,
        _ => 0,
    };

    private static bool HasCurrentPrices(IReadOnlyCollection<SecurityTransaction> transactions, PriceHistory prices, DateOnly day) =>
        PortfolioCalculator.Calculate(transactions, day).Values
            .Where(p => p.IsOpen)
            .All(p => prices.PriceDateAt(p.SecurityId, day) is { } priced && day.DayNumber - priced.DayNumber <= MaxPriceAgeDays);
}
