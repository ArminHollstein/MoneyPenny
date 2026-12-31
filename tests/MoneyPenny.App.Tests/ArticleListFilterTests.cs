using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.App.Tests;

/// <summary>Artikelliste: Suche, „Nur ohne Kategorie“ und die Reihenfolge beim Gruppieren nach Kategorie.</summary>
public class ArticleListFilterTests
{
    private static ArticleRow Row(int id, string name, string? path, string? merchant = null) =>
        new(new ArticleOverview(id, name, merchant, path is null ? null : id, 1, 1m, null, null), path ?? "Ohne Kategorie", null);

    // Reihenfolge wie von der Seite geliefert: jüngster Kauf zuerst.
    private static readonly ArticleRow[] All =
    [
        Row(1, "Seife", "Drogerie"),
        Row(2, "JA H-Milch 1,5%", "Lebensmittel › Milch"),
        Row(3, "Brezel", null, "MUSTERBAECKER"),
        Row(4, "Milch 3,5%", "Lebensmittel › Milch"),
        Row(5, "Shampoo", "Drogerie"),
        Row(6, "Kaffee", null),
    ];

    private static int[] Ids(IEnumerable<ArticleRow> rows) => rows.Select(r => r.Article.Id).ToArray();

    [Fact]
    public void Ungrouped_KeepsOrder_AndSearchesNameCategoryAndMerchant()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6], Ids(ArticleListFilter.Apply(All, null, onlyUncategorized: false, grouped: false)));
        Assert.Equal([2, 4], Ids(ArticleListFilter.Apply(All, "milch", false, false)));
        Assert.Equal([1, 5], Ids(ArticleListFilter.Apply(All, "drog", false, false)));
        Assert.Equal([3], Ids(ArticleListFilter.Apply(All, "baecker", false, false)));
        Assert.Equal([4], Ids(ArticleListFilter.Apply(All, "milch 3,5", false, false)));
    }

    [Fact]
    public void OnlyUncategorized_ShowsArticlesWithoutCategory()
    {
        Assert.Equal([3, 6], Ids(ArticleListFilter.Apply(All, null, onlyUncategorized: true, grouped: false)));
        Assert.Equal([6], Ids(ArticleListFilter.Apply(All, "kaffee", onlyUncategorized: true, grouped: true)));
    }

    [Fact]
    public void Grouped_PutsUncategorizedFirst_ThenCategoriesByPath_KeepingOrderWithin()
    {
        Assert.Equal([3, 6, 1, 5, 2, 4], Ids(ArticleListFilter.Apply(All, null, onlyUncategorized: false, grouped: true)));
    }
}
