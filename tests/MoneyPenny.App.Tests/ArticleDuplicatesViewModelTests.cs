using MoneyPenny.App.ViewModels;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.App.Tests;

public class ArticleDuplicatesViewModelTests
{
    private static ArticleRow Row(int id, string name, int purchases) =>
        new(new ArticleOverview(id, name, "MUSTERMARKT", null, purchases, 0m, null, null), "Ohne Kategorie", null);

    [Fact]
    public void ArticleWithMorePurchases_StandsFirst_AndUnknownArticlesAreSkipped()
    {
        var dialog = new ArticleDuplicatesViewModel(null!, null!);
        var rows = new[] { Row(1, "Apfel gron", 1), Row(2, "Apfel grün", 7) };

        dialog.Initialize(
        [
            new PossibleDuplicate(1, 2, "APFEL GRON", "APFEL GRUEN", ArticleSimilarityReason.Typo),
            new PossibleDuplicate(1, 99, "APFEL GRON", "APFEL GRAN", ArticleSimilarityReason.Typo), // Artikel nicht mehr da
        ], rows);

        var pair = Assert.Single(dialog.Rows);
        Assert.Equal(("Apfel grün (7 Käufe)", "Apfel gron (1 Kauf)"), (pair.FirstText, pair.SecondText));
        Assert.Equal("MUSTERMARKT · fast gleich geschrieben: APFEL GRUEN ↔ APFEL GRON", pair.DetailText);
        Assert.StartsWith("1 Paar(e)", dialog.Intro);
    }
}
