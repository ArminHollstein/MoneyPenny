using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Summe einer Kategorie auf der betrachteten Ebene; <see cref="IsDirect"/> = Beträge direkt in der Elternkategorie.</summary>
/// <param name="PreviousAmount">Betrag im Vorjahreszeitraum; leer, wenn es keinen Vergleich gibt.</param>
public sealed record CategoryShare(int? CategoryId, string Name, string? Color, decimal Amount, bool CanDrillDown, bool IsDirect = false,
    decimal? PreviousAmount = null)
{
    /// <summary>Veränderung gegenüber dem Vorjahreszeitraum.</summary>
    public decimal? Change => PreviousAmount is { } previous ? Amount - previous : null;
}

public static class CategoryBreakdown
{
    public const string UncategorizedName = "Ohne Kategorie";

    /// <summary>
    /// Summiert Einnahmen oder Ausgaben je Kategorie unterhalb von <paramref name="parentId"/> (<c>null</c> = Hauptkategorien).
    /// Tiefere Unterkategorien zählen zu ihrem Vorfahren auf dieser Ebene, Beträge direkt in der Elternkategorie
    /// erscheinen als eigener Eintrag. Sortiert absteigend nach Betrag.
    /// </summary>
    public static IReadOnlyList<CategoryShare> Of(IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        CategoryDirection direction, int? parentId)
    {
        var hierarchy = classifier.Hierarchy;
        var sums = new Dictionary<(int? Id, bool Direct), decimal>();
        foreach (var entry in entries.Where(e => classifier.DirectionOf(e) == direction))
        {
            if (BucketOf(entry.CategoryId, hierarchy, parentId) is { } bucket)
            {
                sums[bucket] = sums.GetValueOrDefault(bucket) + classifier.ValueOf(entry);
            }
        }

        return sums.Where(s => s.Value != 0)
            .Select(s => ToShare(s.Key.Id, s.Key.Direct, s.Value, hierarchy))
            .OrderByDescending(s => s.Amount)
            .ToList();
    }

    /// <summary>Ergänzt die Beträge um die derselben Kategorie im Vergleichszeitraum (0, wenn sie dort fehlte).</summary>
    public static IReadOnlyList<CategoryShare> WithPrevious(IReadOnlyList<CategoryShare> current, IReadOnlyList<CategoryShare> previous)
    {
        var previousAmounts = previous.ToDictionary(s => (s.CategoryId, s.IsDirect), s => s.Amount);
        return current.Select(s => s with { PreviousAmount = previousAmounts.GetValueOrDefault((s.CategoryId, s.IsDirect)) }).ToList();
    }

    private static (int? Id, bool Direct)? BucketOf(int? categoryId, CategoryHierarchy hierarchy, int? parentId)
    {
        if (categoryId is not { } id || hierarchy.Find(id) is null)
        {
            return parentId is null ? (null, false) : null;
        }

        var path = hierarchy.AncestorsAndSelf(id).Reverse().ToList();
        if (parentId is null)
        {
            return (path[0].Id, false);
        }

        var index = path.FindIndex(c => c.Id == parentId);
        return index switch
        {
            < 0 => null,
            _ when index == path.Count - 1 => (parentId, true),
            _ => (path[index + 1].Id, false),
        };
    }

    private static CategoryShare ToShare(int? id, bool direct, decimal amount, CategoryHierarchy hierarchy)
    {
        if (id is not { } categoryId || hierarchy.Find(categoryId) is not { } category)
        {
            return new CategoryShare(null, UncategorizedName, null, amount, CanDrillDown: false);
        }

        var color = hierarchy.ColorOf(categoryId);
        var hasChildren = hierarchy.ChildrenOf(categoryId).Any();
        return direct
            ? new CategoryShare(categoryId, DirectName(category.Name, hasChildren), color, amount, CanDrillDown: false, IsDirect: true)
            : new CategoryShare(categoryId, category.Name, color, amount, hasChildren);
    }

    /// <summary>„(direkt)“ unterscheidet die Elternkategorie von ihren Kindern; ohne Kinder (gewählte Einzelkategorie) braucht es das nicht.</summary>
    private static string DirectName(string name, bool hasChildren) => hasChildren ? $"{name} (direkt)" : name;
}
