using System.ComponentModel;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Categories;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class CategoryTools(DatabaseAccess database, CategoryService categories)
{
    [McpServerTool(Name = "list_categories", Title = "Kategorien auflisten", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Listet den Kategoriebaum mit Pfad (z. B. „Wohnen › Strom“), Art (Expense = Ausgabe, Income = Einnahme), "
                 + "Fixkosten und Steuerrelevanz. Die Pfade sind die gültigen Werte für den Parameter category anderer Werkzeuge.")]
    public async Task<IReadOnlyList<CategoryOverview>> ListCategories(CancellationToken ct = default)
    {
        await database.EnsureOpenAsync(ct);
        return CategoryOverview.From(await categories.GetHierarchyAsync(ct));
    }
}
