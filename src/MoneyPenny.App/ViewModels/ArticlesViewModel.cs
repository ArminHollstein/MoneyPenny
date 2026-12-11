using System.Collections.ObjectModel;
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

    /// <summary>Der Händlerschlüssel ist schon großgeschrieben und bereinigt („MUSTERLADEN“).</summary>
    public string MerchantText => Article.MerchantKey ?? "alle Händler";

    public string PurchasesText => Article.Purchases == 1 ? "1 Kauf" : $"{Article.Purchases} Käufe";

    public string SpentText => MoneyFormat.Format(Article.Spent);

    public string? LastPriceText => Article is { LastUnitPrice: { } price, LastPurchase: { } date }
        ? $"zuletzt {MoneyFormat.Format(price)} am {date:dd.MM.yyyy}"
        : null;
}

/// <summary>Ein Kauf im Verlauf des gewählten Artikels.</summary>
public sealed record ArticlePurchaseRow(ArticlePurchase Purchase)
{
    public string DateText => Purchase.Date.ToString("dd.MM.yyyy");
    public string Merchant => Purchase.Merchant;
    /// <summary>Käufe von Bons ohne erkannte Menge zählen als 1 Stück (wie im Bon-Dialog).</summary>
    public string QuantityText => (Purchase.Quantity ?? 1m).ToString("0.###", MoneyFormat.Culture);
    public string UnitPriceText => MoneyFormat.Format(Purchase.UnitPrice);
    public decimal Amount => Purchase.Amount;

    /// <summary>Bezahlter Betrag nach Rabatt; der Hinweis nennt den Rabatt, falls einer abgezogen ist.</summary>
    public string? AmountToolTip => Purchase.Discount == 0 ? null : $"Nach Rabatt ({MoneyFormat.Format(Purchase.Discount)})";
}

/// <summary>
/// Artikel aus den Kassenbons: Liste mit Suche, je Artikel Preisverlauf und Käufe. Von hier aus Bon öffnen, Artikel bearbeiten
/// oder zusammenführen und verknüpfte Buchungen nach den aktuellen Kategorien neu aufteilen.
/// </summary>
public sealed partial class ArticlesViewModel(ArticleService articles, CategoryService categories, EditorLauncher editors, DialogService dialogs)
    : PageViewModel(dialogs)
{
    private IReadOnlyList<ArticleRow> _all = [];

    public ObservableCollection<ArticleRow> Rows { get; } = [];
    public ObservableCollection<ArticlePurchaseRow> Purchases { get; } = [];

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

    partial void OnSelectedRowChanged(ArticleRow? value) => _ = RunAsync(LoadPurchasesAsync);

    /// <summary>Esc in der Liste: Auswahl aufheben, der Detailbereich verschwindet.</summary>
    [RelayCommand]
    private void ClearSelection() => SelectedRow = null;

    protected override async Task LoadAsync()
    {
        var selectedId = SelectedRow?.Article.Id;
        var hierarchy = await categories.GetHierarchyAsync();
        _all = (await articles.GetOverviewAsync())
            .OrderByDescending(a => a.LastPurchase).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => a.CategoryId is { } id && hierarchy.Find(id) is not null
                ? new ArticleRow(a, hierarchy.PathOf(id), hierarchy.ColorOf(id))
                : new ArticleRow(a, "Ohne Kategorie", null))
            .ToList();
        IsEmpty = _all.Count == 0;
        ApplySearch();
        SelectedRow = Rows.FirstOrDefault(r => r.Article.Id == selectedId) ?? Rows.FirstOrDefault();
    }

    private void ApplySearch()
    {
        var terms = (SearchText ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Rows.ReplaceWith(_all.Where(r => terms.All(t =>
            r.Name.Contains(t, StringComparison.CurrentCultureIgnoreCase)
            || r.CategoryPath.Contains(t, StringComparison.CurrentCultureIgnoreCase)
            || r.MerchantText.Contains(t, StringComparison.CurrentCultureIgnoreCase))));
    }

    private async Task LoadPurchasesAsync()
    {
        if (SelectedRow is not { } row)
        {
            Purchases.Clear();
            PriceSeries = [];
            return;
        }
        var purchases = await articles.GetPurchasesAsync(row.Article.Id);
        Purchases.ReplaceWith(purchases.OrderByDescending(p => p.Date).Select(p => new ArticlePurchaseRow(p)));

        Theme = ChartTheme.Current;
        PriceDateAxes = [Charts.LabelAxis(purchases.Select(p => p.Date.ToString("dd.MM.yy", MoneyFormat.Culture)), Theme)];
        PriceMoneyAxes = [Charts.MoneyAxis(Theme, startAtZero: true)];
        PriceSeries = [Charts.Line("Preis", purchases.Select(p => p.UnitPrice), ChartColors.Accent)];
    }

    [RelayCommand]
    private async Task EditAsync(ArticleRow? row)
    {
        if ((row ?? SelectedRow) is { } target && await editors.EditArticleAsync(target.Article, _all.Select(r => r.Article).ToList()) is { } message)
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
        var linked = await articles.CountLinkedAsync(row.Article.Id);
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
            var count = await articles.SaveAsync(row.Article.Id, row.Name, row.Article.CategoryId, resplitLinked: true);
            Dialogs.ShowSuccess($"{count} Buchung(en) neu aufgeteilt.");
        });
    }

    [RelayCommand]
    private async Task OpenReceiptAsync(ArticlePurchaseRow? purchase)
    {
        if (purchase is not null && await editors.EditReceiptAsync(purchase.Purchase.ReceiptId))
        {
            await RunAsync(LoadAsync);
        }
    }
}
