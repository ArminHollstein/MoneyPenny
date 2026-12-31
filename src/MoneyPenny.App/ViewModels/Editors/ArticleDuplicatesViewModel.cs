using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Ein Paar möglicher Doppelter: beide Artikel mit Händler und Käufen, darunter die ähnlichen Bontexte.</summary>
public sealed record ArticleDuplicateRow(PossibleDuplicate Duplicate, ArticleRow First, ArticleRow Second)
{
    public string FirstText => $"{First.Name} ({First.PurchasesText})";
    public string SecondText => $"{Second.Name} ({Second.PurchasesText})";

    public string DetailText => $"{First.MerchantText} · {ReasonText}: {Duplicate.FirstReceiptText} ↔ {Duplicate.SecondReceiptText}";

    private string ReasonText => Duplicate.Reason switch
    {
        ArticleSimilarityReason.Spacing => "gleich bis auf Leerzeichen",
        ArticleSimilarityReason.Abbreviation => "abgekürzt",
        _ => "fast gleich geschrieben",
    };

    public bool Involves(int articleId) => First.Article.Id == articleId || Second.Article.Id == articleId;
}

/// <summary>
/// Paare ähnlicher Artikel beim selben Händler zum Aufräumen: zusammenführen (der bekannte Dialog, vorbelegt mit dem Artikel mit
/// mehr Käufen) oder als „nicht doppelt“ markieren – das wird gemerkt. Geändert wird je Paar sofort; „Schließen“ beendet nur.
/// </summary>
public sealed partial class ArticleDuplicatesViewModel(ArticleService articles, EditorLauncher editors) : EditorViewModel
{
    public override string Title => "Mögliche Doppelte";
    public override bool ShowSaveButton => false;
    public override string CancelButtonText => "_Schließen";
    public override double DialogWidth => 640;

    public ObservableCollection<ArticleDuplicateRow> Rows { get; } = [];

    [ObservableProperty]
    public partial string Intro { get; set; } = "";

    /// <summary>Ergebnis für die Seite: wie viele Paare zusammengeführt wurden, und welche Buchungen dabei neu aufgeteilt.</summary>
    public int MergedCount { get; private set; }

    public List<int> ResplitIds { get; } = [];

    /// <summary>Hat sich etwas geändert (zusammengeführt oder markiert)? Dann lädt die Seite neu.</summary>
    public bool Changed { get; private set; }

    public void Initialize(IReadOnlyList<PossibleDuplicate> duplicates, IReadOnlyList<ArticleRow> rows)
    {
        var byId = rows.ToDictionary(r => r.Article.Id);
        foreach (var duplicate in duplicates)
        {
            if (byId.TryGetValue(duplicate.FirstArticleId, out var first) && byId.TryGetValue(duplicate.SecondArticleId, out var second))
            {
                Rows.Add(first.Article.Purchases >= second.Article.Purchases
                    ? new ArticleDuplicateRow(duplicate, first, second)
                    : new ArticleDuplicateRow(duplicate with
                    {
                        FirstArticleId = duplicate.SecondArticleId, SecondArticleId = duplicate.FirstArticleId,
                        FirstReceiptText = duplicate.SecondReceiptText, SecondReceiptText = duplicate.FirstReceiptText,
                    }, second, first));
            }
        }
        UpdateIntro();
    }

    /// <summary>Den bekannten Zusammenführen-Dialog für das Paar öffnen; danach entfallen alle Paare mit dem aufgegangenen Artikel.</summary>
    [RelayCommand]
    private async Task MergeAsync(ArticleDuplicateRow row)
    {
        if (await editors.MergeArticlesAsync([row.First, row.Second]) is not var (_, resplitIds))
        {
            return;
        }
        MergedCount++;
        ResplitIds.AddRange(resplitIds);
        Changed = true;
        // Welcher bleibt, entscheidet der Dialog – beide Artikel verlassen die Liste, die Seite zeigt den neuen Stand.
        foreach (var gone in Rows.Where(r => r.Involves(row.First.Article.Id) || r.Involves(row.Second.Article.Id)).ToList())
        {
            Rows.Remove(gone);
        }
        UpdateIntro();
    }

    [RelayCommand]
    private async Task DismissAsync(ArticleDuplicateRow row)
    {
        ErrorMessage = null;
        try
        {
            await articles.DismissDuplicateAsync(row.First.Article.Id, row.Second.Article.Id);
        }
        catch (Domain.Common.DomainException ex)
        {
            ErrorMessage = ex.Message;
            return;
        }
        Changed = true;
        Rows.Remove(row);
        UpdateIntro();
    }

    private void UpdateIntro() => Intro = Rows.Count == 0
        ? "Keine möglichen Doppelten mehr."
        : $"{Rows.Count} Paar(e) von Artikeln desselben Händlers mit ähnlichem Bontext – vermutlich ein Lesefehler oder eine andere " +
          "Abkürzung. Zusammenführen oder als „nicht doppelt“ markieren; beides gilt sofort.";

    protected override Task SaveCoreAsync() => Task.CompletedTask;
}
