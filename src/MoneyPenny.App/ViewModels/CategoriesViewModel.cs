using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.ViewModels;

public sealed partial class CategoryNodeViewModel(Category category, string color) : ObservableObject
{
    public Category Category { get; } = category;
    public int Id => Category.Id;
    public string Name => Category.Name;
    public string Color => color;
    public bool IsFixedCost => Category.IsFixedCost;
    public bool IsTaxRelevant => Category.IsTaxRelevant;
    public bool IsSystem => Category.IsSystem;
    public ObservableCollection<CategoryNodeViewModel> Children { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    /// <summary>Blendet Knoten aus, die weder selbst noch über Nachfahren zum Suchtext passen.</summary>
    public bool ApplyFilter(string? term)
    {
        var childMatches = Children.Aggregate(false, (any, child) => child.ApplyFilter(term) | any);
        var selfMatches = string.IsNullOrWhiteSpace(term) || Name.Contains(term.Trim(), StringComparison.CurrentCultureIgnoreCase);
        IsVisible = selfMatches || childMatches;
        if (!string.IsNullOrWhiteSpace(term) && childMatches)
        {
            IsExpanded = true;
        }
        return IsVisible;
    }
}

public sealed partial class CategoriesViewModel(
    CategoryService categories,
    EditorLauncher editors,
    DialogService dialogs) : PageViewModel(dialogs)
{
    private CategoryHierarchy _hierarchy = new([]);

    public ObservableCollection<CategoryNodeViewModel> ExpenseRoots { get; } = [];
    public ObservableCollection<CategoryNodeViewModel> IncomeRoots { get; } = [];
    public ObservableCollection<CategoryOption> ParentOptions { get; } = [];
    public IReadOnlyList<string> Colors => ColorPalette.Colors;

    public IReadOnlyList<Option<CategoryDirection>> Directions { get; } =
    [
        new(CategoryDirection.Expense, "Ausgabe"),
        new(CategoryDirection.Income, "Einnahme"),
    ];

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanDelete), nameof(EditorTitle))]
    public partial CategoryNodeViewModel? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanDelete), nameof(EditorTitle))]
    public partial bool IsCreating { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRoot))]
    public partial CategoryOption? EditParent { get; set; }

    [ObservableProperty]
    public partial Option<CategoryDirection>? EditDirection { get; set; }

    [ObservableProperty]
    public partial bool EditIsFixedCost { get; set; }

    [ObservableProperty]
    public partial bool EditIsTaxRelevant { get; set; }

    [ObservableProperty]
    public partial string? EditColor { get; set; }

    public bool HasSelection => Selected is not null || IsCreating;
    public bool CanDelete => Selected is not null && !IsCreating && !Selected.IsSystem;
    public bool IsRoot => EditParent?.Id is null;
    public string EditorTitle => IsCreating ? "Neue Kategorie" : Selected?.Name ?? "";

    private static readonly CategoryOption NoParent = new(null, "— Hauptkategorie —", "— Hauptkategorie —", 0, null, null);

    protected override async Task LoadAsync()
    {
        var selectedId = Selected?.Id;
        _hierarchy = await categories.GetHierarchyAsync();
        var expanded = AllNodes().Where(n => n.IsExpanded).Select(n => n.Id).ToHashSet();

        ExpenseRoots.Clear();
        IncomeRoots.Clear();
        foreach (var root in _hierarchy.ChildrenOf(null))
        {
            var node = BuildNode(root, expanded);
            (root.Direction == CategoryDirection.Income ? IncomeRoots : ExpenseRoots).Add(node);
        }
        ApplySearch();

        var reselect = AllNodes().FirstOrDefault(n => n.Id == selectedId);
        if (reselect is not null)
        {
            reselect.IsSelected = true;
        }
        Selected = reselect;
    }

    partial void OnSearchTextChanged(string? value) => ApplySearch();

    partial void OnSelectedChanged(CategoryNodeViewModel? value)
    {
        if (value is null)
        {
            return;
        }
        IsCreating = false;
        LoadEditor(value.Category.ParentId, value.Category.Direction, value.Name, value.Category.IsFixedCost,
            value.Category.Color, excludeSubtreeOf: value.Id, isTaxRelevant: value.Category.IsTaxRelevant);
    }

    [RelayCommand]
    private void NewRootCategory(CategoryDirection direction) => BeginCreate(null, direction);

    [RelayCommand]
    private void NewSubcategory()
    {
        if (Selected is { } parent)
        {
            BeginCreate(parent.Id, parent.Category.Direction);
        }
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsCreating = false;
        if (Selected is { } selected)
        {
            OnSelectedChanged(selected);
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var draft = new CategoryDraft(IsCreating ? null : Selected?.Id, EditName, EditParent?.Id,
            EditDirection?.Value ?? CategoryDirection.Expense, EditIsFixedCost, IsRoot ? EditColor : null,
            EditIsTaxRelevant);
        await RunAsync(async () =>
        {
            var id = await categories.SaveAsync(draft);
            IsCreating = false;
            Selected = null;
            await LoadAsync();
            var node = AllNodes().First(n => n.Id == id);
            ExpandAncestors(node);
            node.IsSelected = true;
            Selected = node;
            Dialogs.ShowSuccess($"„{node.Name}“ gespeichert.");
        });
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Selected is not { } node)
        {
            return;
        }
        var usage = await categories.GetUsageAsync(node.Id);
        bool deleted;
        if (usage.IsUsed)
        {
            deleted = await editors.DeleteUsedCategoryAsync(node.Id, usage);
        }
        else
        {
            deleted = await Dialogs.ConfirmAsync("Kategorie löschen",
                $"„{_hierarchy.PathOf(node.Id)}“{(node.Children.Count > 0 ? " samt Unterkategorien" : "")} löschen?", "_Löschen", destructive: true);
            if (deleted)
            {
                await RunAsync(() => categories.DeleteAsync(node.Id, null));
            }
        }

        if (deleted)
        {
            Selected = null;
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private Task RemoveUnusedAsync() => RunAsync(async () =>
    {
        var unused = await categories.GetUnusedAsync();
        if (unused.Count == 0)
        {
            Dialogs.ShowInfo("Leere Kategorien", "Alle Kategorien werden verwendet – es gibt nichts zu entfernen.");
            return;
        }
        if (editors.RemoveUnusedCategories(unused) is not { } deleted)
        {
            return;
        }
        await LoadAsync();
        Dialogs.ShowSuccess($"{deleted} leere Kategorie(n) entfernt.");
    });

    private void BeginCreate(int? parentId, CategoryDirection direction)
    {
        IsCreating = true;
        LoadEditor(parentId, direction, "", false, ColorPalette.Colors[0], excludeSubtreeOf: null);
    }

    private void LoadEditor(int? parentId, CategoryDirection direction, string name, bool isFixedCost, string? color, int? excludeSubtreeOf,
        bool isTaxRelevant = false)
    {
        var excluded = excludeSubtreeOf is { } id ? _hierarchy.SelfAndDescendantIds(id) : new HashSet<int>();
        ParentOptions.Clear();
        ParentOptions.Add(NoParent);
        foreach (var option in LookupService.ToOptions(_hierarchy,
                     _hierarchy.Flatten().Where(c => c.Direction == direction && !excluded.Contains(c.Id))))
        {
            ParentOptions.Add(option);
        }

        EditName = name;
        EditParent = ParentOptions.FirstOrDefault(p => p.Id == parentId) ?? NoParent;
        EditDirection = Directions.First(d => d.Value == direction);
        EditIsFixedCost = isFixedCost;
        EditIsTaxRelevant = isTaxRelevant;
        EditColor = color ?? ColorPalette.Colors[0];
    }

    private CategoryNodeViewModel BuildNode(Category category, IReadOnlySet<int> expanded)
    {
        var node = new CategoryNodeViewModel(category, _hierarchy.ColorOf(category.Id)) { IsExpanded = expanded.Contains(category.Id) };
        foreach (var child in _hierarchy.ChildrenOf(category.Id))
        {
            node.Children.Add(BuildNode(child, expanded));
        }
        return node;
    }

    private void ApplySearch()
    {
        foreach (var root in ExpenseRoots.Concat(IncomeRoots))
        {
            root.ApplyFilter(SearchText);
        }
    }

    private void ExpandAncestors(CategoryNodeViewModel node)
    {
        var parentId = node.Category.ParentId;
        while (parentId is { } id && AllNodes().FirstOrDefault(n => n.Id == id) is { } parent)
        {
            parent.IsExpanded = true;
            parentId = parent.Category.ParentId;
        }
    }

    private IEnumerable<CategoryNodeViewModel> AllNodes()
    {
        var stack = new Stack<CategoryNodeViewModel>(ExpenseRoots.Concat(IncomeRoots));
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }
    }
}
