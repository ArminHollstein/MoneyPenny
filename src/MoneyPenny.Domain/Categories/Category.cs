using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Categories;

public enum CategoryDirection
{
    Expense,
    Income,
}

/// <summary>Kategorien, auf die das Programm selbst zugreift (z. B. beim Depot-Import).</summary>
public enum SystemCategoryKey
{
    CapitalIncome,
    Dividends,
    Interest,
    DepotFees,
    CapitalGainsTax,
}

public class Category : Entity
{
    public string Name { get; set; } = "";
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public List<Category> Children { get; set; } = [];
    public CategoryDirection Direction { get; set; }
    public bool IsFixedCost { get; set; }

    /// <summary>Beträge dieser Kategorie (und ihrer Unterkategorien) erscheinen in der Steuer-Jahresübersicht, z. B. Handwerker, Spenden.</summary>
    public bool IsTaxRelevant { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public SystemCategoryKey? SystemKey { get; set; }
    public int SortOrder { get; set; }

    public bool IsSystem => SystemKey is not null;
}
