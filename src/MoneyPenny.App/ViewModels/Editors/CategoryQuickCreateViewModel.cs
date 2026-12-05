using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Kategorie direkt aus einer Auswahlliste heraus anlegen – nur das Nötigste, Feinheiten später unter „Kategorien“.</summary>
public sealed partial class CategoryQuickCreateViewModel(CategoryService categories, LookupService lookup) : EditorViewModel
{
    private static readonly CategoryOption NoParent = new(null, "Keine – neue Hauptkategorie", "Keine – neue Hauptkategorie", 0, null, null);

    public override string Title => "Neue Kategorie";
    public override double DialogWidth => 460;

    public List<CategoryOption> Parents { get; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRoot))]
    public partial CategoryOption? SelectedParent { get; set; }

    [ObservableProperty]
    public partial bool IsIncome { get; set; }

    [ObservableProperty]
    public partial bool IsFixedCost { get; set; }

    /// <summary>Nur Hauptkategorien wählen ihre Richtung; Unterkategorien übernehmen die der Hauptkategorie.</summary>
    public bool IsRoot => SelectedParent?.Id is null;

    /// <summary>Die angelegte Kategorie als Auswahleintrag.</summary>
    public CategoryOption? Created { get; private set; }

    public async Task InitializeAsync(string name, CategoryOption? parent)
    {
        Name = name;
        Parents.Add(NoParent);
        Parents.AddRange(await lookup.GetCategoriesAsync());
        SelectedParent = Parents.FirstOrDefault(p => p.Id is not null && p.Id == parent?.Id) ?? NoParent;
    }

    protected override async Task SaveCoreAsync()
    {
        var parentDirection = SelectedParent?.Direction;
        var direction = IsRoot ? (IsIncome ? CategoryDirection.Income : CategoryDirection.Expense) : parentDirection ?? CategoryDirection.Expense;
        var color = IsRoot ? ColorPalette.Colors[Parents.Count % ColorPalette.Colors.Count] : null;
        var id = await categories.SaveAsync(new CategoryDraft(null, Name, SelectedParent?.Id, direction, IsFixedCost, color));
        Created = (await lookup.GetCategoriesAsync()).FirstOrDefault(c => c.Id == id);
    }
}
