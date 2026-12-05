using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Liefert die Einträge für Konto- und Kategorie-Auswahllisten.</summary>
public sealed class LookupService(AccountService accounts, CategoryService categories)
{
    public static readonly CategoryOption NoCategory = new(null, "Keine Kategorie", "Keine Kategorie", 0, null, null);
    public static readonly CategoryOption AllCategories = new(null, "Alle Kategorien", "Alle Kategorien", 0, null, null);
    public static readonly AccountOption AllAccounts = new(null, "Alle Konten");

    public async Task<IReadOnlyList<AccountOption>> GetAccountsAsync(bool includeArchived = false)
    {
        var all = await accounts.GetAllAsync(includeArchived);
        return all.Select(ToOption).ToList();
    }

    /// <summary>
    /// Aktive Konten plus die archivierten, die ein bearbeiteter Eintrag bereits verwendet – sonst würde die Auswahl still auf ein
    /// anderes Konto springen und Speichern den Eintrag verschieben.
    /// </summary>
    public async Task<IReadOnlyList<AccountOption>> GetAccountsInUseAsync(params int?[] usedAccountIds)
    {
        var all = await accounts.GetAllAsync(includeArchived: true);
        return all.Where(a => !a.IsArchived || usedAccountIds.Contains(a.Id)).Select(ToOption).ToList();
    }

    private static AccountOption ToOption(Account a) =>
        new(a.Id, a.IsArchived ? $"{a.Name} (archiviert)" : a.Name, a.Bank?.Name ?? DisplayNames.Of(a.Type), a.Type);

    public async Task<IReadOnlyList<CategoryOption>> GetCategoriesAsync()
    {
        var hierarchy = await categories.GetHierarchyAsync();
        return ToOptions(hierarchy, hierarchy.Flatten().OrderBy(c => hierarchy.RootOf(c.Id).Direction == CategoryDirection.Income ? 1 : 0));
    }

    public static IReadOnlyList<CategoryOption> ToOptions(CategoryHierarchy hierarchy, IEnumerable<Category> categories) =>
        categories.Select(c => new CategoryOption(c.Id, c.Name, hierarchy.PathOf(c.Id), hierarchy.DepthOf(c.Id), c.Direction,
            hierarchy.ColorOf(c.Id))).ToList();
}
