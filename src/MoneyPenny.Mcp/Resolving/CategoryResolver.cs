using ModelContextProtocol;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Mcp.Resolving;

/// <summary>
/// Kategoriename oder -pfad (wie in <c>list_categories</c>) → Kategorie. Der volle Pfad („Wohnen › Strom“) ist immer
/// eindeutig; der Name allein nur, wenn er nur einmal vorkommt.
/// </summary>
internal static class CategoryResolver
{
    private const int MaxSuggestions = 8;
    private static readonly char[] PathSeparators = ['›', '>', '/'];

    /// <exception cref="McpException">Unbekannt oder mehrdeutig; die Meldung nennt passende Pfade.</exception>
    public static Category Resolve(CategoryHierarchy categories, string input)
    {
        var wanted = Normalize(input);
        var all = categories.All.Select(c => (Category: c, Path: categories.PathOf(c.Id))).ToList();

        var byPath = all.Where(c => Same(c.Path, wanted)).ToList();
        if (byPath.Count == 1)
        {
            return byPath[0].Category;
        }

        var byName = all.Where(c => Same(c.Category.Name, wanted)).ToList();
        return byName.Count switch
        {
            1 => byName[0].Category,
            > 1 => throw new McpException($"„{input}“ ist nicht eindeutig. Gemeint ist eine von: {Join(byName)}."),
            _ => throw NotFound(input, wanted, all),
        };
    }

    private static McpException NotFound(string input, string wanted, List<(Category Category, string Path)> all)
    {
        var similar = all.Where(c => c.Path.Contains(wanted, StringComparison.OrdinalIgnoreCase)).Take(MaxSuggestions).ToList();
        var hint = similar.Count > 0
            ? $" Ähnlich: {Join(similar)}."
            : " Alle Kategorien liefert list_categories.";
        return new McpException($"Kategorie „{input}“ nicht gefunden.{hint}");
    }

    /// <summary>„Wohnen > Strom“ und „Wohnen/Strom“ zählen wie „Wohnen › Strom“.</summary>
    private static string Normalize(string input) =>
        string.Join(CategoryHierarchy.PathSeparator,
            input.Split(PathSeparators, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b, StringComparison.OrdinalIgnoreCase);

    private static string Join(IEnumerable<(Category Category, string Path)> categories) => string.Join("; ", categories.Select(c => c.Path));
}
