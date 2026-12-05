namespace MoneyPenny.Domain.Reporting;

/// <summary>Ausgaben und Einnahmen der Buchungen mit einem Tag; <see cref="Count"/> zählt Buchungen, nicht Teilbeträge.</summary>
public sealed record TagTotal(string Name, decimal Expenses, decimal Income, int Count)
{
    public decimal Balance => Income - Expenses;
}

public static class TagStatistics
{
    /// <summary>
    /// Summen je Tag, größte Ausgaben zuerst. Eine Buchung mit mehreren Tags zählt bei jedem Tag voll – die Summen über alle
    /// Tags ergeben deshalb nicht die Gesamtausgaben. Tags schreiben sich ohne Beachtung der Groß-/Kleinschreibung gleich.
    /// </summary>
    public static IReadOnlyList<TagTotal> ByTag(IEnumerable<ReportEntry> entries,
        IReadOnlyDictionary<int, IReadOnlyList<string>> tagsByTransaction, CategoryClassifier classifier) =>
        entries
            .SelectMany(e => TagsOf(e, tagsByTransaction).Select(tag => (Tag: tag, Entry: e)))
            .GroupBy(x => x.Tag, StringComparer.CurrentCultureIgnoreCase)
            .Select(g =>
            {
                var summary = CashflowStatistics.Summarize(g.Select(x => x.Entry), classifier);
                return new TagTotal(g.Key, summary.Expenses, summary.Income, g.Select(x => x.Entry.TransactionId).Distinct().Count());
            })
            .OrderByDescending(t => t.Expenses)
            .ThenByDescending(t => t.Income)
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static IEnumerable<string> TagsOf(ReportEntry entry, IReadOnlyDictionary<int, IReadOnlyList<string>> tagsByTransaction) =>
        tagsByTransaction.TryGetValue(entry.TransactionId, out var tags) ? tags.Distinct(StringComparer.CurrentCultureIgnoreCase) : [];
}
