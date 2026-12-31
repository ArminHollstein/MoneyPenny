using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels.Editors;

namespace MoneyPenny.App.Tests;

public class SplitLineViewModelTests
{
    [Fact]
    public void ArticleLabel_PutsTheArticleBelowItsCategoryPath_SoTheLabelShowsItLarge()
    {
        var line = new SplitLineViewModel(() => { })
        {
            SelectedCategory = new CategoryOption(7, "Käse", "Lebensmittel › Käse", 1, null, null),
        };
        Assert.False(line.HasArticle);
        Assert.Null(line.ArticleLabel);

        line.ArticleName = "Schweiz. Appenzeller";

        Assert.True(line.HasArticle);
        Assert.Equal("Lebensmittel › Käse › Schweiz. Appenzeller", line.ArticleLabel);

        line.SelectedCategory = new CategoryOption(null, "Keine Kategorie", "Keine Kategorie", 0, null, null);
        Assert.Equal("Keine Kategorie › Schweiz. Appenzeller", line.ArticleLabel);
    }

    [Fact]
    public void ArticleLabel_OfADiscount_SaysItCountsLikeThePositionAbove()
    {
        var line = new SplitLineViewModel(() => { })
        {
            SelectedCategory = new CategoryOption(7, "Käse", "Lebensmittel › Käse", 1, null, null),
            ArticleName = "Preisvorteil",
            IsDiscount = true,
        };

        Assert.Equal("Wie darüber: Lebensmittel › Käse › Preisvorteil", line.ArticleLabel);
    }
}
