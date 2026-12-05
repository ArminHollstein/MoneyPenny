namespace MoneyPenny.Domain.Investments;

public sealed record DividendYear(int Year, decimal Gross, decimal Taxes)
{
    public decimal Net => Gross - Taxes;
}

public static class DividendStatistics
{
    public static IReadOnlyList<DividendYear> ByYear(IEnumerable<SecurityTransaction> transactions) =>
        transactions.Where(t => t.Type == SecurityTransactionType.Dividend)
            .GroupBy(t => t.Date.Year)
            .OrderBy(g => g.Key)
            .Select(g => new DividendYear(g.Key, g.Sum(t => t.Amount), g.Sum(t => t.Taxes)))
            .ToList();

    /// <summary>Bruttoausschüttungen von <paramref name="from"/> bis einschließlich <paramref name="to"/>.</summary>
    public static decimal Between(IEnumerable<SecurityTransaction> transactions, DateOnly from, DateOnly to) =>
        transactions.Where(t => t.Type == SecurityTransactionType.Dividend && t.Date >= from && t.Date <= to).Sum(t => t.Amount);

    /// <summary>Bruttoausschüttungen der letzten zwölf Monate bis einschließlich <paramref name="asOf"/>.</summary>
    public static decimal LastTwelveMonths(IEnumerable<SecurityTransaction> transactions, DateOnly asOf) =>
        InLastTwelveMonths(transactions, asOf).Sum(t => t.Amount);

    /// <summary>
    /// Erwartete Bruttoausschüttungen der nächsten zwölf Monate: Ausschüttung je Stück aus den letzten zwölf Monaten
    /// mal heutigem Bestand. Zugekaufte Stücke zählen so mit, verkaufte Positionen fallen heraus.
    /// </summary>
    public static decimal ForecastNextTwelveMonths(IReadOnlyCollection<SecurityTransaction> transactions, DateOnly asOf)
    {
        var current = PortfolioCalculator.Calculate(transactions, asOf);
        decimal forecast = 0;
        foreach (var dividend in InLastTwelveMonths(transactions, asOf).Where(t => t.SecurityId is not null))
        {
            var securityId = dividend.SecurityId!.Value;
            var quantityThen = PortfolioCalculator.QuantityAt(transactions, securityId, dividend.Date);
            var quantityNow = current.GetValueOrDefault(securityId)?.Quantity ?? 0;
            if (quantityThen > 0)
            {
                forecast += dividend.Amount / quantityThen * quantityNow;
            }
        }
        return Math.Round(forecast, 2);
    }

    private static IEnumerable<SecurityTransaction> InLastTwelveMonths(IEnumerable<SecurityTransaction> transactions, DateOnly asOf) =>
        transactions.Where(t => t.Type == SecurityTransactionType.Dividend && t.Date > asOf.AddYears(-1) && t.Date <= asOf);
}
