using System.Collections.ObjectModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.ViewModels;

/// <summary>Ein Artikel in der Liste: Kategorie, Händler und Kennzahlen.</summary>
public sealed record ArticleRow(ArticleOverview Article, string CategoryPath, string? CategoryColor)
{
    public string Name => Article.Name;

    public string CategoryName => CategoryHierarchy.SplitPath(CategoryPath).Name;

    public string? CategoryParents => CategoryHierarchy.SplitPath(CategoryPath).Parents;

    public bool IsUncategorized => Article.CategoryId is null;

    /// <summary>„Erkennt auch: H MILCH, HALTBARE MILCH“ – Bontexte aus zusammengeführten Artikeln.</summary>
    public string? AlsoRecognizedText => Article.AlsoRecognized is { Count: > 0 } keys ? $"Erkennt auch: {string.Join(", ", keys)}" : null;

    /// <summary>Der Händlerschlüssel ist schon großgeschrieben und bereinigt („MUSTERLADEN“).</summary>
    public string MerchantText => Article.MerchantKey ?? "alle Händler";

    public string PurchasesText => Article.Purchases == 1 ? "1 Kauf" : $"{Article.Purchases} Käufe";

    public string SpentText => MoneyFormat.Format(Article.Spent);

    public string? LastPriceText => Article is { LastUnitPrice: { } price, LastPurchase: { } date }
        ? $"zuletzt {MoneyFormat.Format(price)} am {date:dd.MM.yyyy}"
        : null;
}

/// <summary>Ein Bon ohne Buchung im Hinweis der Artikelseite: „Lidl · 26.11.2026 · Summe 45,05 € · 14 Positionen“.</summary>
public sealed record UnlinkedReceiptRow(ReceiptSummary Receipt)
{
    public string Text => $"{Receipt.Merchant} · {Receipt.PurchaseDate:dd.MM.yyyy} · Summe {MoneyFormat.Format(Receipt.Total)} · {Receipt.ItemCount} Positionen";
}

/// <summary>
/// Welche Artikel die Liste zeigt und in welcher Reihenfolge: Suche über Name, Kategorie und Händler, optional nur Artikel ohne
/// Kategorie. Gruppiert stehen die Artikel nach Kategorie sortiert, „Ohne Kategorie“ zuerst (dort ist noch etwas zu tun);
/// innerhalb einer Kategorie bleibt die Reihenfolge von <paramref name="all"/>.
/// </summary>
public static class ArticleListFilter
{
    public static IEnumerable<ArticleRow> Apply(IEnumerable<ArticleRow> all, string? searchText, bool onlyUncategorized, bool grouped)
    {
        var terms = (searchText ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = all.Where(r => (!onlyUncategorized || r.IsUncategorized) && terms.All(t => Matches(r, t)));
        return grouped
            ? rows.OrderBy(r => r.IsUncategorized ? 0 : 1).ThenBy(r => r.CategoryPath, StringComparer.CurrentCultureIgnoreCase)
            : rows;
    }

    private static bool Matches(ArticleRow row, string term) =>
        row.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
        || row.CategoryPath.Contains(term, StringComparison.CurrentCultureIgnoreCase)
        || row.MerchantText.Contains(term, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>
/// Artikel aus den Kassenbons: Liste mit Suche, je Artikel Preisverlauf und die Bons, auf denen er steht – der gewählte Bon mit
/// Bild und Positionen. Von hier aus Bon bearbeiten, seine Buchung anzeigen, Artikel bearbeiten
/// oder zusammenführen, Artikel ohne Käufe entfernen und verknüpfte Buchungen nach den aktuellen Kategorien neu aufteilen. Mehrere markierte Artikel
/// bekommen gemeinsam eine Kategorie. Die Liste lässt sich nach Kategorie gruppieren und auf Artikel ohne Kategorie filtern.
/// Bons ohne Buchung (aus älteren Versionen) stehen oben als Hinweis – zum Verknüpfen oder Löschen.
/// </summary>
public sealed partial class ArticlesViewModel : PageViewModel
{
    private readonly ArticleService _articles;
    private readonly ReceiptService _receipts;
    private readonly CategoryService _categories;
    private readonly EditorLauncher _editors;
    private readonly AppNavigator _navigator;
    private readonly AppSettingsStore _settings;
    private IReadOnlyList<ArticleRow> _all = [];
    private bool _settingsLoaded;

    public ArticlesViewModel(ArticleService articles, CategoryService categories, EditorLauncher editors, AppNavigator navigator,
        AppSettingsStore settings, ReceiptPreviewViewModel preview, ReceiptService receipts, DialogService dialogs) : base(dialogs)
    {
        _receipts = receipts;
        Preview = preview;
        _articles = articles;
        _categories = categories;
        _editors = editors;
        _navigator = navigator;
        _settings = settings;
        RowsView = new ListCollectionView(Rows);
        SelectedItems.CollectionChanged += (_, _) => OnSelectionChanged();
        Preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReceiptPreviewViewModel.TransactionId))
            {
                ShowTransactionCommand.NotifyCanExecuteChanged();
            }
        };
    }

    public ObservableCollection<ArticleRow> Rows { get; } = [];

    /// <summary>Bons ohne Buchung – jeder gehört verknüpft oder, wenn doppelt eingelesen, gelöscht.</summary>
    public ObservableCollection<UnlinkedReceiptRow> UnlinkedReceipts { get; } = [];

    [ObservableProperty]
    public partial string? UnlinkedReceiptsText { get; set; }

    /// <summary>Die Liste, wie sie angezeigt wird – mit Gruppen je Kategorie, wenn <see cref="GroupByCategory"/> an ist.</summary>
    public ListCollectionView RowsView { get; }

    /// <summary>Liste nach Kategorie gruppieren; wird gespeichert.</summary>
    [ObservableProperty]
    public partial bool GroupByCategory { get; set; }

    /// <summary>Nur Artikel ohne Kategorie zeigen – zum Einsortieren.</summary>
    [ObservableProperty]
    public partial bool OnlyUncategorized { get; set; }

    [ObservableProperty]
    public partial int UncategorizedCount { get; set; }

    /// <summary>Paare ähnlicher Artikel beim selben Händler, die nicht als „nicht doppelt“ markiert sind.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowPossibleDuplicatesCommand))]
    public partial int PossibleDuplicateCount { get; set; }

    private IReadOnlyList<PossibleDuplicate> _duplicates = [];

    private bool HasPossibleDuplicates() => PossibleDuplicateCount > 0;

    /// <summary>Mögliche Doppelte paarweise zusammenführen oder verwerfen; danach zeigt die Liste den neuen Stand.</summary>
    [RelayCommand(CanExecute = nameof(HasPossibleDuplicates))]
    private async Task ShowPossibleDuplicatesAsync()
    {
        var result = _editors.ShowPossibleDuplicates(_duplicates, _all);
        if (!result.Changed)
        {
            return;
        }
        await RunAsync(LoadAsync);
        if (result.MergedCount == 0)
        {
            return;
        }
        var message = $"{result.MergedCount} Paar(e) zusammengeführt.";
        if (result.ResplitIds.Count == 0)
        {
            Dialogs.ShowSuccess(message);
            return;
        }
        message += $" {result.ResplitIds.Count} Buchung(en) neu aufgeteilt.";
        Dialogs.ShowSuccess(message, _navigator.ShowTransactionsAction(result.ResplitIds, $"{message} ({DateTime.Now:HH:mm} Uhr)"));
    }

    /// <summary>Die Bons des gewählten Artikels, jüngster zuerst.</summary>
    public ObservableCollection<ArticleReceiptRow> Receipts { get; } = [];

    [ObservableProperty]
    public partial ArticleReceiptRow? SelectedReceipt { get; set; }

    /// <summary>Bild und Positionen des gewählten Bons.</summary>
    public ReceiptPreviewViewModel Preview { get; }

    /// <summary>Alle markierten Artikel (Strg/Umschalt-Klick); von der Liste über <c>SelectedItemsSync</c> gefüllt.</summary>
    public ObservableCollection<ArticleRow> SelectedItems { get; } = [];

    [ObservableProperty]
    public partial int SelectionCount { get; set; }

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial ArticleRow? SelectedRow { get; set; }

    public bool HasSelection => SelectedRow is not null;

    [ObservableProperty]
    public partial ISeries[] PriceSeries { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] PriceDateAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] PriceMoneyAxes { get; set; } = [];

    [ObservableProperty]
    public partial ChartTheme Theme { get; set; } = ChartTheme.Current;

    partial void OnSearchTextChanged(string? value) => ApplySearch();

    partial void OnOnlyUncategorizedChanged(bool value) => ApplySearch();

    partial void OnGroupByCategoryChanged(bool value)
    {
        RowsView.GroupDescriptions.Clear();
        if (value)
        {
            RowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ArticleRow.CategoryPath)));
        }
        ApplySearch();
        if (_settingsLoaded)
        {
            _settings.Current.ArticlesGroupByCategory = value;
            _settings.Save();
        }
    }

    partial void OnSelectedRowChanged(ArticleRow? value) => _ = RunAsync(LoadPurchasesAsync);

    partial void OnSelectedReceiptChanged(ArticleReceiptRow? value) => _ = RunAsync(LoadPreviewAsync);

    /// <summary>Esc in der Liste oder „Markierung aufheben“: Auswahl aufheben, der Detailbereich verschwindet.</summary>
    [RelayCommand]
    private void ClearSelection()
    {
        SelectedItems.Clear();
        SelectedRow = null;
    }

    private void OnSelectionChanged()
    {
        SelectionCount = SelectedItems.Count;
        AssignCategoryCommand.NotifyCanExecuteChanged();
        MergeCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Nur Artikel ohne Käufe: Die Käufe eines anderen gingen sonst verloren – dafür gibt es das Zusammenführen.</summary>
    private bool CanDelete() => SelectedItems.Count > 0 && SelectedItems.All(r => r.Article.Purchases == 0);

    /// <summary>Die markierten Artikel ohne Käufe entfernen – Reste, nachdem ihre Bonpositionen anderen Artikeln zugeordnet wurden.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        var selected = SelectedItems.ToList();
        var what = selected.Count == 1 ? $"„{selected[0].Name}“" : $"{selected.Count} Artikel";
        if (!await Dialogs.ConfirmAsync("Artikel entfernen",
                $"{what} ohne Käufe entfernen? Neue Bons mit diesem Text legen den Artikel bei Bedarf wieder an.", "_Entfernen",
                destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            var count = await _articles.DeleteUnusedAsync(selected.Select(r => r.Article.Id).ToList());
            SelectedItems.Clear();
            SelectedRow = null;
            await LoadAsync();
            Dialogs.ShowSuccess(count == 1 ? $"{what} entfernt." : $"{count} Artikel entfernt.");
        });
    }

    private bool CanMerge() => SelectedItems.Count > 1;

    /// <summary>Die markierten Artikel zu einem zusammenführen; danach ist der zusammengeführte Artikel gewählt.</summary>
    [RelayCommand(CanExecute = nameof(CanMerge))]
    private async Task MergeAsync()
    {
        var selected = SelectedItems.ToList();
        if (await _editors.MergeArticlesAsync(selected) is not var (targetName, resplitIds))
        {
            return;
        }
        await RunAsync(async () =>
        {
            SelectedItems.Clear();
            await LoadAsync();
            SelectedRow = Rows.FirstOrDefault(r => r.Name == targetName && selected.Any(s => s.Article.Id == r.Article.Id)) ?? SelectedRow;
        });
        var message = $"{selected.Count} Artikel zu „{targetName}“ zusammengeführt.";
        if (resplitIds.Count == 0)
        {
            Dialogs.ShowSuccess(message);
            return;
        }
        message += $" {resplitIds.Count} Buchung(en) neu aufgeteilt.";
        Dialogs.ShowSuccess(message, _navigator.ShowTransactionsAction(resplitIds, $"{message} ({DateTime.Now:HH:mm} Uhr)"));
    }

    private bool CanAssignCategory() => SelectedItems.Count > 0;

    /// <summary>Allen markierten Artikeln dieselbe Kategorie geben – auch einer im Dialog neu angelegten.</summary>
    [RelayCommand(CanExecute = nameof(CanAssignCategory))]
    private async Task AssignCategoryAsync()
    {
        var selected = SelectedItems.Select(r => r.Article).ToList();
        if (await _editors.AssignArticleCategoryAsync(selected) is not var (category, resplitIds))
        {
            return;
        }
        var ids = selected.Select(a => a.Id).ToHashSet();
        await RunAsync(async () =>
        {
            await LoadAsync();
            RestoreSelection(ids, SelectedRow?.Article.Id);
        });
        ReportAssignment(selected.Count, category, resplitIds);
    }

    /// <summary>
    /// Markiert die Artikel wieder; der zuletzt gewählte steht vorn, weil die Liste den ersten markierten als gewählten
    /// Artikel (Details rechts) meldet.
    /// </summary>
    private void RestoreSelection(IReadOnlySet<int> articleIds, int? currentId)
    {
        if (articleIds.Count == 0)
        {
            return;
        }
        SelectedItems.ReplaceWith(Rows.Where(r => articleIds.Contains(r.Article.Id)).OrderBy(r => r.Article.Id == currentId ? 0 : 1));
    }

    private void ReportAssignment(int count, CategoryOption category, IReadOnlyList<int> resplitIds)
    {
        var message = category.Id is null
            ? $"Bei {count} Artikel(n) wurde die Kategorie entfernt."
            : $"{count} Artikel → „{category.Path}“ zugeordnet.";
        if (resplitIds.Count == 0)
        {
            Dialogs.ShowSuccess(message);
            return;
        }
        message += $" {resplitIds.Count} Buchung(en) neu aufgeteilt.";
        Dialogs.ShowSuccess(message, _navigator.ShowTransactionsAction(resplitIds, $"{message} ({DateTime.Now:HH:mm} Uhr)"));
    }

    protected override async Task LoadAsync()
    {
        if (!_settingsLoaded)
        {
            GroupByCategory = _settings.Current.ArticlesGroupByCategory;
            _settingsLoaded = true;
        }
        var selectedId = SelectedRow?.Article.Id;
        await LoadUnlinkedReceiptsAsync();
        var hierarchy = await _categories.GetHierarchyAsync();
        _all = (await _articles.GetOverviewAsync())
            .OrderByDescending(a => a.LastPurchase).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => a.CategoryId is { } id && hierarchy.Find(id) is not null
                ? new ArticleRow(a, hierarchy.PathOf(id), hierarchy.ColorOf(id))
                : new ArticleRow(a, "Ohne Kategorie", null))
            .ToList();
        IsEmpty = _all.Count == 0;
        UncategorizedCount = _all.Count(r => r.IsUncategorized);
        _duplicates = await _articles.GetPossibleDuplicatesAsync();
        PossibleDuplicateCount = _duplicates.Count;
        if (UncategorizedCount == 0)
        {
            OnlyUncategorized = false;
        }
        ApplySearch();
        SelectedRow = Rows.FirstOrDefault(r => r.Article.Id == selectedId) ?? Rows.FirstOrDefault();
    }

    private async Task LoadUnlinkedReceiptsAsync()
    {
        UnlinkedReceipts.ReplaceWith((await _receipts.GetUnlinkedAsync()).Select(r => new UnlinkedReceiptRow(r)));
        UnlinkedReceiptsText = UnlinkedReceipts.Count switch
        {
            0 => null,
            1 => "1 Kassenbon gehört zu keiner Buchung",
            var n => $"{n} Kassenbons gehören zu keiner Buchung",
        };
    }

    /// <summary>Bon ohne Buchung im Bon-Dialog öffnen – dort die passende Buchung wählen.</summary>
    [RelayCommand]
    private async Task LinkUnlinkedReceiptAsync(UnlinkedReceiptRow row)
    {
        if (await _editors.EditReceiptAsync(row.Receipt.ReceiptId))
        {
            await RunAsync(LoadAsync);
        }
    }

    /// <summary>Bon ohne Buchung löschen, etwa wenn derselbe Einkauf doppelt eingelesen ist.</summary>
    [RelayCommand]
    private async Task DeleteUnlinkedReceiptAsync(UnlinkedReceiptRow row)
    {
        if (!await Dialogs.ConfirmAsync("Kassenbon löschen",
                $"{row.Text}\n\nDer Bon gehört zu keiner Buchung. Löschen, wenn derselbe Einkauf schon mit Buchung erfasst ist? "
                + "Artikel, die dann auf keinem Bon mehr stehen, werden mit entfernt.", "_Löschen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            var removed = await _receipts.DeleteUnlinkedAsync(row.Receipt.ReceiptId);
            await LoadAsync();
            Dialogs.ShowSuccess($"Kassenbon vom {row.Receipt.PurchaseDate:dd.MM.yyyy} gelöscht."
                                + (removed.Count > 0 ? $" Entfernte Artikel: {string.Join(", ", removed)}." : ""));
        });
    }

    /// <summary>Liste neu filtern; markierte Artikel, die sichtbar bleiben, bleiben markiert.</summary>
    private void ApplySearch()
    {
        var marked = SelectedItems.Select(r => r.Article.Id).ToHashSet();
        var current = SelectedRow?.Article.Id;
        Rows.ReplaceWith(ArticleListFilter.Apply(_all, SearchText, OnlyUncategorized, GroupByCategory));
        RestoreSelection(marked, current);
    }

    private async Task LoadPurchasesAsync()
    {
        if (SelectedRow is not { } row)
        {
            Receipts.Clear();
            PriceSeries = [];
            return;
        }
        var purchases = await _articles.GetPurchasesAsync(row.Article.Id);
        if (SelectedRow?.Article.Id != row.Article.Id)
        {
            return; // inzwischen ein anderer Artikel gewählt
        }
        // Erst leeren: Zeilen sind Records – ein gleicher Bon eines anderen Artikels gälte sonst als unverändert, und die
        // Vorschau hielte die Hervorhebung des vorigen Artikels.
        var receiptId = SelectedReceipt?.ReceiptId;
        SelectedReceipt = null;
        Receipts.ReplaceWith(ArticleReceiptRow.From(purchases));
        SelectedReceipt = Receipts.FirstOrDefault(r => r.ReceiptId == receiptId) ?? Receipts.FirstOrDefault();

        Theme = ChartTheme.Current;
        PriceDateAxes = [Charts.LabelAxis(purchases.Select(p => p.Date.ToString("dd.MM.yy", MoneyFormat.Culture)), Theme)];
        PriceMoneyAxes = [Charts.MoneyAxis(Theme, startAtZero: true)];
        PriceSeries = [Charts.Line("Preis", purchases.Select(p => p.UnitPrice), ChartColors.Accent)];
    }

    [RelayCommand]
    private async Task EditAsync(ArticleRow? row)
    {
        if ((row ?? SelectedRow) is { } target && await _editors.EditArticleAsync(target.Article, _all.Select(r => r.Article).ToList()) is { } message)
        {
            Dialogs.ShowSuccess(message);
            await RunAsync(LoadAsync);
        }
    }

    /// <summary>Alle verknüpften Buchungen mit diesem Artikel nach den aktuellen Artikelkategorien neu aufteilen.</summary>
    [RelayCommand]
    private async Task ResplitAsync()
    {
        if (SelectedRow is not { } row)
        {
            return;
        }
        var linked = await _articles.CountLinkedAsync(row.Article.Id);
        if (linked == 0)
        {
            Dialogs.ShowInfo("Nichts neu aufzuteilen", $"„{row.Name}“ steckt in keinem Kassenbon mit verknüpfter Buchung.");
            return;
        }
        if (!await Dialogs.ConfirmAsync("Aufteilungen neu berechnen",
                $"{linked} Buchung(en) mit „{row.Name}“ werden nach den aktuellen Kategorien ihrer Artikel neu aufgeteilt. Von Hand geänderte Aufteilungen dieser Buchungen gehen dabei verloren.",
                "_Neu aufteilen"))
        {
            return;
        }
        await RunAsync(async () =>
        {
            var count = await _articles.SaveAsync(row.Article.Id, row.Name, row.Article.CategoryId, resplitLinked: true);
            Dialogs.ShowSuccess($"{count} Buchung(en) neu aufgeteilt.");
        });
    }

    /// <summary>Bild und Positionen des gewählten Bons laden, die Positionen des gewählten Artikels hervorgehoben.</summary>
    private async Task LoadPreviewAsync()
    {
        if (SelectedReceipt is { } receipt && SelectedRow is { } row)
        {
            await Preview.LoadAsync(receipt.ReceiptId, row.Article.Id);
        }
        else
        {
            Preview.Clear();
        }
    }

    private bool CanShowTransaction() => Preview.TransactionId is not null;

    /// <summary>Die Buchung, die der gewählte Bon aufteilt, in der Buchungsliste zeigen.</summary>
    [RelayCommand(CanExecute = nameof(CanShowTransaction))]
    private Task ShowTransactionAsync() => Preview.TransactionId is { } id
        ? _navigator.ShowTransactionIdsAsync([id], $"Buchung zum Bon {Preview.Caption}")
        : Task.CompletedTask;

    [RelayCommand]
    private void ShowImage()
    {
        if (Preview.Image is { } image)
        {
            _editors.ShowReceiptImage(image, Preview.Caption);
        }
    }

    /// <summary>Den Bon im Bon-Dialog bearbeiten – aus der Liste (Symbol) oder für den gewählten Bon.</summary>
    [RelayCommand]
    private async Task OpenReceiptAsync(ArticleReceiptRow? receipt)
    {
        if ((receipt ?? SelectedReceipt) is { } target && await _editors.EditReceiptAsync(target.ReceiptId))
        {
            await RunAsync(LoadAsync);
            await RunAsync(LoadPreviewAsync);
        }
    }
}
