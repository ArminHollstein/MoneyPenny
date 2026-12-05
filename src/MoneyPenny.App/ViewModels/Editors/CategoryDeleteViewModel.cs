using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Categories;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Löschen einer verwendeten Kategorie: Buchungen und Regeln können auf eine Ersatzkategorie umgehängt werden.</summary>
public sealed partial class CategoryDeleteViewModel(CategoryService categories) : EditorViewModel
{
    private int _categoryId;

    public override string Title => "Kategorie löschen";
    public override string SaveButtonText => "_Löschen";
    public override bool IsDestructive => true;
    public override double DialogWidth => 480;

    public List<CategoryOption> Replacements { get; } = [];

    [ObservableProperty]
    public partial string Message { get; set; } = "";

    [ObservableProperty]
    public partial CategoryOption? SelectedReplacement { get; set; }

    public async Task InitializeAsync(int categoryId, CategoryUsage usage)
    {
        _categoryId = categoryId;
        var hierarchy = await categories.GetHierarchyAsync();
        var subtree = hierarchy.SelfAndDescendantIds(categoryId);
        var direction = hierarchy.Find(categoryId)!.Direction;

        Replacements.Add(new CategoryOption(null, "Keine – Buchungen werden unkategorisiert", "Keine", 0, null, null));
        Replacements.AddRange(LookupService.ToOptions(hierarchy,
            hierarchy.Flatten().Where(c => !subtree.Contains(c.Id) && c.Direction == direction)));
        SelectedReplacement = Replacements[0];

        var parts = new List<string>();
        if (usage.Splits > 0) parts.Add($"{usage.Splits} Buchung(en)");
        if (usage.Rules > 0) parts.Add($"{usage.Rules} Regel(n)");
        if (usage.Budgets > 0) parts.Add($"{usage.Budgets} Budget(s)");
        if (usage.Articles > 0) parts.Add($"{usage.Articles} Artikel");
        var subcategories = subtree.Count - 1;
        Message = $"„{hierarchy.PathOf(categoryId)}“"
                  + (subcategories > 0 ? $" und {subcategories} Unterkategorie(n)" : "")
                  + $" werden von {string.Join(", ", parts)} verwendet. Wohin sollen diese umgehängt werden?";
    }

    protected override Task SaveCoreAsync() => categories.DeleteAsync(_categoryId, SelectedReplacement?.Id);
}
