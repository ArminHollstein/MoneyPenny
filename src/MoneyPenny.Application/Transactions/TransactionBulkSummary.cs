using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions;

/// <summary>
/// Gemeinsame Werte mehrerer Buchungen für den Mehrfach-Dialog. Die Kategorie wird nur über die Buchungen gebildet, die sie
/// überhaupt erhalten können (<see cref="CategorizableCount"/>); Notiz und Tags betreffen alle.
/// </summary>
/// <param name="CommonTags">Tags, die jede der Buchungen trägt.</param>
public sealed record TransactionBulkSummary(
    int Count,
    decimal Total,
    int CategorizableCount,
    int? CommonCategoryId,
    bool CategoriesDiffer,
    string? CommonNotes,
    bool NotesDiffer,
    IReadOnlyList<string> CommonTags)
{
    public static TransactionBulkSummary Of(IReadOnlyCollection<Transaction> transactions, IReadOnlySet<int> categorizableIds)
    {
        var categories = transactions.Where(t => categorizableIds.Contains(t.Id)).Select(t => t.SingleCategoryId).Distinct().ToList();
        var notes = transactions.Select(t => NormalizedNotes(t.Notes)).Distinct().ToList();
        return new TransactionBulkSummary(
            transactions.Count,
            transactions.Sum(t => t.Amount),
            categorizableIds.Count,
            categories.Count == 1 ? categories[0] : null,
            categories.Count > 1,
            notes.Count == 1 ? notes[0] : null,
            notes.Count > 1,
            TagsOfAll(transactions));
    }

    private static string? NormalizedNotes(string? notes) => string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    private static List<string> TagsOfAll(IReadOnlyCollection<Transaction> transactions)
    {
        if (transactions.Count == 0)
        {
            return [];
        }
        return transactions.First().Tags.Select(t => t.Name)
            .Where(name => transactions.All(t => t.Tags.Any(x => x.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))))
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
