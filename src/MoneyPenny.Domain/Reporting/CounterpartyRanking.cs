using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Domain.Reporting;

public sealed record CounterpartyTotal(string Name, decimal Amount, int Count);

/// <summary>Die größten Empfänger bzw. Zahler nach Summe; Schreibweisen werden ohne Groß-/Kleinschreibung zusammengefasst.</summary>
public static class CounterpartyRanking
{
    public const string UnknownName = "(ohne Namen)";

    public static IReadOnlyList<CounterpartyTotal> Top(IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        CategoryDirection direction, int count) =>
        entries.Where(e => classifier.DirectionOf(e) == direction)
            .GroupBy(e => Normalize(e.Counterparty))
            .Select(g => new CounterpartyTotal(
                g.Key.Length == 0 ? UnknownName : MostCommonSpelling(g),
                g.Sum(classifier.ValueOf),
                g.Select(e => e.TransactionId).Distinct().Count()))
            .Where(t => t.Amount > 0)
            .OrderByDescending(t => t.Amount)
            .Take(count)
            .ToList();

    public static string Normalize(string counterparty) =>
        string.Join(' ', counterparty.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static string MostCommonSpelling(IEnumerable<ReportEntry> entries) =>
        entries.GroupBy(e => e.Counterparty.Trim()).OrderByDescending(g => g.Count()).First().Key;
}
