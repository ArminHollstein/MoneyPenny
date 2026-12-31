using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class UnusedCategoryRowViewModel : ObservableObject
{
    private readonly Action<UnusedCategoryRowViewModel> _selectionChanged;

    public UnusedCategoryRowViewModel(UnusedCategory category, Action<UnusedCategoryRowViewModel> selectionChanged)
    {
        _selectionChanged = selectionChanged;
        Id = category.Id;
        Path = category.Path;
        (var parents, Name) = CategoryHierarchy.SplitPath(category.Path);
        ParentPath = parents is null ? "" : parents + CategoryHierarchy.PathSeparator;
    }

    public int Id { get; }
    public string Path { get; }
    public string Name { get; }

    /// <summary>Übergeordnete Kategorien samt Trennzeichen, leer bei Hauptkategorien.</summary>
    public string ParentPath { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    public bool IsBelow(UnusedCategoryRowViewModel other) => Path.StartsWith(other.Path + CategoryHierarchy.PathSeparator, StringComparison.Ordinal);

    partial void OnIsSelectedChanged(bool value) => _selectionChanged(this);
}

/// <summary>
/// Entfernt Kategorien, die nirgends verwendet werden. Alle sind vorausgewählt; wer eine Unterkategorie behält, behält auch die
/// Kategorien darüber, wer eine Kategorie wählt, wählt ihre Unterkategorien mit.
/// </summary>
public sealed partial class CategoryCleanupViewModel(CategoryService categories) : EditorViewModel
{
    private bool _syncing;

    public override string Title => "Leere Kategorien entfernen";
    public override string SaveButtonText => "_Entfernen";
    public override bool IsDestructive => true;
    public override double DialogWidth => 560;

    public List<UnusedCategoryRowViewModel> Rows { get; } = [];

    public string Intro => $"{Rows.Count} Kategorie(n) werden nirgends verwendet – keine Buchungen, Regeln, Budgets, Artikel oder " +
                           "Daueraufträge, auch nicht in Unterkategorien. Was du abwählst, bleibt erhalten.";

    [ObservableProperty]
    public partial string SelectionText { get; set; } = "";

    /// <summary>Ergebnis für den Aufrufer.</summary>
    public int DeletedCount { get; private set; }

    public void Initialize(IEnumerable<UnusedCategory> unused)
    {
        Rows.Clear();
        Rows.AddRange(unused.Select(u => new UnusedCategoryRowViewModel(u, OnRowSelectionChanged)));
        OnPropertyChanged(nameof(Intro));
        UpdateSelectionText();
    }

    [RelayCommand]
    private void SelectAll() => SetAll(true);

    [RelayCommand]
    private void SelectNone() => SetAll(false);

    private void SetAll(bool selected)
    {
        _syncing = true;
        Rows.ForEach(r => r.IsSelected = selected);
        _syncing = false;
        UpdateSelectionText();
    }

    protected override async Task SaveCoreAsync()
    {
        var selected = Rows.Where(r => r.IsSelected).Select(r => r.Id).ToList();
        if (selected.Count == 0)
        {
            throw new DomainException("Bitte mindestens eine Kategorie auswählen.");
        }
        DeletedCount = await categories.DeleteUnusedAsync(selected);
    }

    private void OnRowSelectionChanged(UnusedCategoryRowViewModel row)
    {
        if (_syncing)
        {
            return;
        }
        _syncing = true;
        var related = row.IsSelected ? Rows.Where(r => r.IsBelow(row)) : Rows.Where(row.IsBelow);
        foreach (var other in related.ToList())
        {
            other.IsSelected = row.IsSelected;
        }
        _syncing = false;
        UpdateSelectionText();
    }

    private void UpdateSelectionText() =>
        SelectionText = $"{Rows.Count(r => r.IsSelected)} von {Rows.Count} ausgewählt";
}
