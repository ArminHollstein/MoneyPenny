using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Reporting;

/// <summary>
/// Eine Kategorie (bzw. „Weitere“) im Verlauf: ein Betrag je Zeitabschnitt, in derselben Reihenfolge wie
/// <see cref="CategoryTrend.Periods"/>. <see cref="IsOther"/> fasst die kleineren Kategorien zusammen, ihre Namen stehen in
/// <see cref="OtherNames"/> (größte zuerst).
/// </summary>
public sealed record CategoryTrendSegment(int? CategoryId, string Name, string? Color, bool IsDirect, bool IsOther,
    IReadOnlyList<decimal> Amounts, IReadOnlyList<string>? OtherNames = null)
{
    public decimal Total => Amounts.Sum();
}

/// <summary>Einnahmen oder Ausgaben je Kategorie und Zeitabschnitt – Grundlage der gestapelten Säulen.</summary>
public sealed record CategoryTrend(IReadOnlyList<DateRange> Periods, IReadOnlyList<CategoryTrendSegment> Segments)
{
    public const int DefaultTopCount = 8;
    public const string OtherName = "Weitere";

    public bool IsEmpty => Segments.Count == 0;

    /// <summary>Summe aller Segmente eines Abschnitts – entspricht der Summe im Ringdiagramm für diesen Abschnitt.</summary>
    public decimal TotalOf(int periodIndex) => Segments.Sum(s => s.Amounts[periodIndex]);

    /// <summary>
    /// Ohne die Abschnitte vor dem ersten mit einem Betrag – für „Alles“, das bei der ersten Buchung überhaupt beginnt, nicht bei
    /// der ersten der gewählten Kategorie. Leere Abschnitte danach bleiben, ebenso alle bei einem leeren Verlauf.
    /// </summary>
    public CategoryTrend WithoutLeadingEmptyPeriods()
    {
        var first = Enumerable.Range(0, Periods.Count).FirstOrDefault(HasAmount, -1);
        if (first <= 0)
        {
            return this;
        }
        return new CategoryTrend(Periods.Skip(first).ToList(),
            Segments.Select(s => s with { Amounts = s.Amounts.Skip(first).ToList() }).ToList());
    }

    private bool HasAmount(int periodIndex) => Segments.Any(s => s.Amounts[periodIndex] != 0);

    /// <summary>
    /// Durchschnitt je Abschnitt über die übergebenen (z. B. sichtbaren) Segmente. Abschnitte ohne Betrag zählen mit 0; der laufende
    /// Abschnitt (endet nicht vor <paramref name="today"/>) zählt nicht, er ist noch unvollständig. <c>null</c> ohne abgeschlossenen
    /// Abschnitt.
    /// </summary>
    public decimal? AverageOf(IEnumerable<CategoryTrendSegment> segments, DateOnly today)
    {
        var completed = Enumerable.Range(0, Periods.Count).Where(i => Periods[i].To < today).ToList();
        if (completed.Count == 0)
        {
            return null;
        }
        return segments.Sum(s => completed.Sum(i => s.Amounts[i])) / completed.Count;
    }

    /// <summary>
    /// Verteilt die Beträge wie <see cref="CategoryBreakdown.Of"/> (gleiche Ebene, gleiche Regeln) auf die Abschnitte von
    /// <paramref name="from"/> bis <paramref name="to"/>. Die <paramref name="topCount"/> größten Kategorien über den ganzen
    /// Zeitraum bekommen ein eigenes Segment, der Rest landet in „Weitere“ – so bleiben Segmente und Farben in allen Säulen gleich.
    /// </summary>
    public static CategoryTrend Of(IEnumerable<ReportEntry> entries, CategoryClassifier classifier, CategoryDirection direction,
        int? parentId, DateOnly from, DateOnly to, TimeGranularity granularity, int topCount = DefaultTopCount)
    {
        var periods = TimeBuckets.Between(from, to, granularity);
        var sharesPerPeriod = SharesPerPeriod(entries, classifier, direction, parentId, periods);
        var ranked = Rank(sharesPerPeriod);
        var shown = ranked.Count <= topCount + 1 ? ranked : ranked.Take(topCount).ToList();

        var segments = shown.Select(share => ToSegment(share, sharesPerPeriod)).ToList();
        if (shown.Count < ranked.Count)
        {
            segments.Add(OtherSegment(ranked.Skip(topCount).ToList(), sharesPerPeriod));
        }
        return new CategoryTrend(periods, segments);
    }

    private static List<IReadOnlyList<CategoryShare>> SharesPerPeriod(IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        CategoryDirection direction, int? parentId, IReadOnlyList<DateRange> periods)
    {
        var entriesPerPeriod = periods.Select(_ => new List<ReportEntry>()).ToList();
        foreach (var entry in entries)
        {
            if (PeriodIndexOf(entry.Date, periods) is { } index)
            {
                entriesPerPeriod[index].Add(entry);
            }
        }
        return entriesPerPeriod.Select(e => CategoryBreakdown.Of(e, classifier, direction, parentId)).ToList();
    }

    /// <summary>Die Abschnitte liegen lückenlos und aufsteigend; Buchungen außerhalb des Zeitraums zählen nicht.</summary>
    private static int? PeriodIndexOf(DateOnly date, IReadOnlyList<DateRange> periods)
    {
        int low = 0, high = periods.Count - 1;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            if (date < periods[mid].From)
            {
                high = mid - 1;
            }
            else if (date > periods[mid].To)
            {
                low = mid + 1;
            }
            else
            {
                return mid;
            }
        }
        return null;
    }

    /// <summary>Alle Kategorien, die in irgendeinem Abschnitt vorkommen, absteigend nach ihrer Summe über den Zeitraum.</summary>
    private static List<CategoryShare> Rank(List<IReadOnlyList<CategoryShare>> sharesPerPeriod) =>
        sharesPerPeriod.SelectMany(s => s)
            .GroupBy(Key)
            .Select(g => g.First() with { Amount = g.Sum(s => s.Amount) })
            .OrderByDescending(s => s.Amount)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static CategoryTrendSegment ToSegment(CategoryShare share, List<IReadOnlyList<CategoryShare>> sharesPerPeriod) =>
        new(share.CategoryId, share.Name, share.Color, share.IsDirect, IsOther: false,
            sharesPerPeriod.Select(period => AmountOf(period, new HashSet<(int?, bool)> { Key(share) })).ToList());

    private static CategoryTrendSegment OtherSegment(List<CategoryShare> rest, List<IReadOnlyList<CategoryShare>> sharesPerPeriod)
    {
        var keys = rest.Select(Key).ToHashSet();
        return new(null, OtherName, null, IsDirect: false, IsOther: true,
            sharesPerPeriod.Select(period => AmountOf(period, keys)).ToList(), rest.Select(s => s.Name).ToList());
    }

    private static decimal AmountOf(IReadOnlyList<CategoryShare> period, IReadOnlySet<(int?, bool)> keys) =>
        period.Where(s => keys.Contains(Key(s))).Sum(s => s.Amount);

    private static (int?, bool) Key(CategoryShare share) => (share.CategoryId, share.IsDirect);
}
