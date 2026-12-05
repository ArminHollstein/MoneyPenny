namespace MoneyPenny.Domain.Investments;

/// <summary>Kurshistorie aller Wertpapiere für Bewertungen zu beliebigen Stichtagen.</summary>
public sealed class PriceHistory
{
    private readonly Dictionary<int, SecurityPrice[]> _bySecurity;

    public PriceHistory(IEnumerable<SecurityPrice> prices)
    {
        _bySecurity = prices.GroupBy(p => p.SecurityId)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Date).ThenBy(p => p.Source == PriceSource.Manual).ThenBy(p => p.Id).ToArray());
    }

    /// <summary>Letzter bekannter Kurs bis einschließlich <paramref name="date"/>; am selben Tag hat ein manueller Kurs Vorrang.</summary>
    public decimal? PriceAt(int securityId, DateOnly date) => Find(securityId, date)?.Price;

    /// <summary>Datum des Kurses, den <see cref="PriceAt"/> liefert – um veraltete Kurse zu erkennen.</summary>
    public DateOnly? PriceDateAt(int securityId, DateOnly date) => Find(securityId, date)?.Date;

    private SecurityPrice? Find(int securityId, DateOnly date)
    {
        if (!_bySecurity.TryGetValue(securityId, out var prices))
        {
            return null;
        }

        int low = 0, high = prices.Length - 1, found = -1;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            if (prices[mid].Date <= date)
            {
                found = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }
        return found < 0 ? null : prices[found];
    }
}

public sealed record DepotValuePoint(DateOnly Date, decimal MarketValue, decimal CostBasis)
{
    public decimal Gain => MarketValue - CostBasis;
}

public static class DepotHistory
{
    /// <summary>
    /// Depotwert und Einstand am Ende von <paramref name="date"/>. Positionen ohne Kurs bis dahin werden –
    /// wie auf der Depotseite – mit ihrem Einstand bewertet.
    /// </summary>
    public static DepotValuePoint ValueAt(IEnumerable<SecurityTransaction> transactions, PriceHistory prices, DateOnly date)
    {
        var open = PortfolioCalculator.Calculate(transactions, date).Values.Where(p => p.IsOpen).ToList();
        return new DepotValuePoint(date, open.Sum(p => MarketValue(p, prices, date)), open.Sum(p => p.CostBasis));
    }

    public static decimal MarketValue(PositionState position, PriceHistory prices, DateOnly date) =>
        prices.PriceAt(position.SecurityId, date) is { } price ? position.MarketValue(price) : position.CostBasis;

    /// <summary>Veränderung des Depotwerts von Beginn <paramref name="from"/> bis Ende <paramref name="to"/>.</summary>
    public static DepotChange ChangeBetween(IReadOnlyCollection<SecurityTransaction> transactions, PriceHistory prices, DateOnly from, DateOnly to)
    {
        var before = from.AddDays(-1);
        return new DepotChange(ValueAt(transactions, prices, before), ValueAt(transactions, prices, to), NetInvested(transactions, before, to));
    }

    /// <summary>
    /// Netto ins Depot geflossenes Geld nach <paramref name="after"/> bis einschließlich <paramref name="upTo"/>: Käufe und
    /// Einlieferungen samt Nebenkosten, abzüglich Verkaufserlösen und Auslieferungen. Dividenden landen auf dem Konto, nicht im Depot.
    /// </summary>
    public static decimal NetInvested(IEnumerable<SecurityTransaction> transactions, DateOnly after, DateOnly upTo) =>
        transactions.Where(t => t.Date > after && t.Date <= upTo).Sum(t => t.Type switch
        {
            SecurityTransactionType.Buy or SecurityTransactionType.DeliveryIn => t.Volume + t.Fees + t.Taxes,
            SecurityTransactionType.Sell => -(t.Volume - t.Fees - t.Taxes),
            SecurityTransactionType.DeliveryOut => -t.Volume,
            _ => 0m,
        });
}

/// <summary>Veränderung des Depotwerts in einem Zeitraum, aufgeteilt in eingezahltes Geld und Kursentwicklung.</summary>
/// <param name="Start">Stand am Ende des Vortags des Zeitraums.</param>
public sealed record DepotChange(DepotValuePoint Start, DepotValuePoint End, decimal NetInvested)
{
    public decimal Total => End.MarketValue - Start.MarketValue;

    /// <summary>Was über das eingezahlte Geld hinaus dazukam – realisiert oder nicht, nach Gebühren und Steuern auf Käufe/Verkäufe.</summary>
    public decimal MarketGain => Total - NetInvested;
}
