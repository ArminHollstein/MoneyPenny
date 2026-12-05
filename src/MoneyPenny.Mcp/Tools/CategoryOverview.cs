using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Kategorie für <c>list_categories</c>; der Pfad enthält die übergeordneten Kategorien („Wohnen › Strom“).</summary>
internal sealed record CategoryOverview(string Path, string Name, string Direction, bool IsFixedCost, bool IsTaxRelevant)
{
    public static IReadOnlyList<CategoryOverview> From(CategoryHierarchy hierarchy) =>
        hierarchy.Flatten()
            .Select(c => new CategoryOverview(hierarchy.PathOf(c.Id), c.Name, c.Direction.ToString(), c.IsFixedCost, c.IsTaxRelevant))
            .ToList();
}
