using System.Globalization;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.Controls;

/// <summary>Vorschlag für Namen und Elternkategorie, wenn aus der Kategorie-Auswahl heraus angelegt wird.</summary>
public sealed record CategoryCreateSuggestion(string Name, CategoryOption? Parent)
{
    private static readonly string[] InputSeparators = ["/", "›", ">"];

    /// <summary>Beschriftung des Anlegen-Buttons; nennt die vorbelegte Elternkategorie, damit die Vorbelegung sichtbar ist.</summary>
    public string Label => (Name.Length > 0, Parent) switch
    {
        (false, null) => "Neue Kategorie anlegen …",
        (false, { } parent) => $"Neue Kategorie in „{parent.Name}“ anlegen …",
        (true, null) => $"Neue Kategorie „{Name}“ anlegen …",
        (true, { } parent) => $"„{Name}“ in „{parent.Name}“ anlegen …",
    };

    /// <summary>
    /// Ohne Suchtext ist der markierte Eintrag die Elternkategorie. Mit Suchtext wird nur ein Pfad wie „Wohnen/Wasser“
    /// zerlegt – ein beim Tippen automatisch markierter Treffer wäre als Elternkategorie Zufall.
    /// </summary>
    public static CategoryCreateSuggestion From(string filter, CategoryOption? highlighted, IEnumerable<CategoryOption> options)
    {
        var text = filter.Trim();
        if (text.Length == 0)
        {
            return new("", highlighted is { Id: not null } ? highlighted : null);
        }
        return FromPath(text, options) ?? new(text, null);
    }

    /// <summary>„Wohnen/Wasser“ oder „Wohnen › Nebenkosten/Wasser“; ohne eindeutige Elternkategorie <c>null</c>.</summary>
    private static CategoryCreateSuggestion? FromPath(string text, IEnumerable<CategoryOption> options)
    {
        var segments = text.Split(InputSeparators, StringSplitOptions.TrimEntries);
        if (segments.Length < 2 || segments[..^1].Any(s => s.Length == 0))
        {
            return null;
        }
        var parent = FindParent(segments[..^1], options.Where(o => o.Id is not null).ToList());
        return parent is null ? null : new(segments[^1], parent);
    }

    /// <summary>Erst über den vollen Pfad, bei einem einzelnen Namen auch über einen eindeutigen Kategorienamen.</summary>
    private static CategoryOption? FindParent(string[] parentSegments, List<CategoryOption> candidates)
    {
        var path = string.Join(CategoryHierarchy.PathSeparator, parentSegments);
        return Single(candidates.Where(o => SameText(o.Path, path)))
            ?? (parentSegments.Length == 1 ? Single(candidates.Where(o => SameText(o.Name, path))) : null);
    }

    private static CategoryOption? Single(IEnumerable<CategoryOption> matches)
    {
        var list = matches.Take(2).ToList();
        return list.Count == 1 ? list[0] : null;
    }

    private static bool SameText(string a, string b) =>
        CultureInfo.CurrentCulture.CompareInfo.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;
}
