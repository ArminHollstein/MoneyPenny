namespace MoneyPenny.Domain.Investments;

/// <summary>Ein Kurs an einem Tag.</summary>
public readonly record struct PricePoint(DateOnly Date, decimal Price);

/// <summary>Kennzahlen eines Kursverlaufs: Veränderung vom ersten bis zum letzten Kurs, Hoch und Tief.</summary>
public sealed record PriceStatistics(PricePoint Start, PricePoint Current, PricePoint High, PricePoint Low)
{
    public decimal Change => Current.Price - Start.Price;
    public decimal? ChangePercent => Start.Price == 0 ? null : Change / Start.Price;
}

/// <summary>Tageskurse eines Wertpapiers aus allen Quellen (Kursquelle, Beleg, von Hand) als eine Reihe.</summary>
public static class PriceSeries
{
    /// <summary>Ein Kurs je Tag, aufsteigend; gibt es mehrere, gilt der von Hand erfasste (wie bei der Bewertung).</summary>
    public static IReadOnlyList<PricePoint> Daily(IEnumerable<SecurityPrice> prices) =>
        prices.GroupBy(p => p.Date)
            .Select(g => g.OrderByDescending(p => p.Source == PriceSource.Manual).First())
            .OrderBy(p => p.Date)
            .Select(p => new PricePoint(p.Date, p.Price))
            .ToList();

    /// <summary>
    /// Kurse ab <paramref name="from"/>. Der letzte Kurs davor wird als Startwert mitgenommen, damit z. B. „1 Monat“
    /// auch dann ab dem Monatsbeginn vergleicht, wenn am ersten Tag nicht gehandelt wurde.
    /// </summary>
    public static IReadOnlyList<PricePoint> Since(IReadOnlyList<PricePoint> daily, DateOnly from)
    {
        var start = daily.Count(p => p.Date <= from) - 1;
        return daily.Skip(Math.Max(start, 0)).ToList();
    }

    public static PriceStatistics? Statistics(IReadOnlyList<PricePoint> points) => points.Count == 0
        ? null
        : new PriceStatistics(points[0], points[^1], points.MaxBy(p => p.Price), points.MinBy(p => p.Price));

    /// <summary>Der Kurs vor dem letzten bis <paramref name="asOf"/> – Vergleichswert für „seit Vortag“.</summary>
    public static PricePoint? Previous(IReadOnlyList<PricePoint> daily, DateOnly asOf)
    {
        var upTo = daily.Where(p => p.Date <= asOf).ToList();
        return upTo.Count >= 2 ? upTo[^2] : null;
    }
}
