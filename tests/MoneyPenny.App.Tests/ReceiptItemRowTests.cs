using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.Tests;

public class ReceiptItemRowTests
{
    private static readonly CategoryOption Food = new(3, "Lebensmittel", "Lebensmittel", 0, null, null);

    private static ReceiptItemRowViewModel Row(ProposedItem? item, Action? changed = null) =>
        new(item, "Musterladen", Food, changed ?? (() => { }));

    private static ProposedItem Proposed(DraftItem draft, int? articleId = 7, ArticleMatch match = ArticleMatch.Existing) =>
        new(draft, articleId, "Milch 1,5%", 3, match);

    [Fact]
    public void KnownArticle_StaysLinked_AndANewNameRenamesIt()
    {
        var row = Row(Proposed(new DraftItem("MILCH 1,5% 1L", 1.09m) { Quantity = 2, UnitPrice = 0.55m }));

        Assert.Equal(new ReceiptItemInput("MILCH 1,5% 1L", 1.09m, 7, "Milch 1,5%", 3, 2, 0.55m), row.ToInput());
        Assert.False(row.IsRenamed);

        row.ArticleName = "Haltbare Milch";

        Assert.True(row.IsRenamed);
        Assert.StartsWith("Benennt „Milch 1,5%“ auf allen Bons um", row.HintText);
        Assert.Equal((7, "Haltbare Milch"), (row.ToInput().ArticleId, row.ToInput().ArticleName));

        row.ArticleName = "";
        Assert.Equal((7, "Milch 1,5%"), (row.ToInput().ArticleId, row.ToInput().ArticleName)); // leer: Name bleibt
    }

    [Fact]
    public void SimilarArticle_IsOnlyOffered_UntilAccepted()
    {
        var drugstore = new CategoryOption(5, "Drogerie", "Drogerie", 0, null, null);
        var item = new ProposedItem(new DraftItem("Apfel gron", 2.49m), null, "Apfel gron", 3, ArticleMatch.MerchantHistory)
        {
            Similar = new SimilarArticleSuggestion(11, "Apfel grün", 5, "APFEL GRUEN"),
        };
        var row = new ReceiptItemRowViewModel(item, "Musterladen", Food, () => { }, drugstore);

        Assert.True(row.HasSimilar);
        Assert.Equal("Ähnlich: „Apfel grün“ – übernehmen", row.SimilarText);
        Assert.Contains("APFEL GRUEN", row.SimilarToolTip);
        Assert.Equal((null, "Apfel gron"), (row.ToInput().ArticleId, row.ToInput().ArticleName)); // ohne Klick: neuer Artikel

        row.AcceptSimilarCommand.Execute(null);

        Assert.False(row.HasSimilar);
        Assert.False(row.IsRenamed);
        Assert.Null(row.ChangedArticleId);
        Assert.Equal(new ReceiptItemInput("Apfel gron", 2.49m, 11, "Apfel grün", 5, 1, 2.49m), row.ToInput());
    }

    [Fact]
    public void SimilarArticle_IsNotOfferedOnADiscountRow()
    {
        var item = new ProposedItem(new DraftItem("Apfel gron", 2.49m), null, "Apfel gron", 3, ArticleMatch.None)
        {
            Similar = new SimilarArticleSuggestion(11, "Apfel grün", null, "APFEL GRUEN"),
        };
        var row = Row(item);

        row.ToggleDiscountCommand.Execute(null);

        Assert.False(row.HasSimilar);
    }

    [Fact]
    public void QuantityTimesUnitPrice_GivesTheAmount_AndTheAmountGivesTheUnitPrice()
    {
        var row = Row(Proposed(new DraftItem("Kochkäse", 5.97m), null, ArticleMatch.None));

        row.QuantityText = "3";
        Assert.Equal(("5,97", "17,91"), (row.UnitPriceText, row.AmountText));
        row.UnitPriceText = "1,99";
        Assert.Equal("5,97", row.AmountText);

        row.AmountText = "5,50"; // Rabatt an der Kasse
        Assert.Equal((5.50m, (decimal?)3m, (decimal?)1.83m), (row.ToInput().Amount, row.ToInput().Quantity, row.ToInput().UnitPrice));

        row.QuantityText = "0,512";
        Assert.Equal(("1,83", "0,94"), (row.UnitPriceText, row.AmountText));
    }

    [Fact]
    public void WithoutQuantity_OnePieceAtTheAmount_IsTheDefault()
    {
        var row = Row(Proposed(new DraftItem("Pfand", -0.25m), null, ArticleMatch.None));

        Assert.Equal(("1", "-0,25", "-0,25"), (row.QuantityText, row.UnitPriceText, row.AmountText));

        row.AmountText = "-0,50";
        Assert.Equal("-0,50", row.UnitPriceText);
    }

    [Fact]
    public void NewRow_StartsWithOnePiece_AndTakesTheTypedAmountAsUnitPrice()
    {
        var row = Row(null);

        Assert.Equal(("1", ""), (row.QuantityText, row.UnitPriceText));
        row.AmountText = "2,49";
        Assert.Equal("2,49", row.UnitPriceText);
    }

    [Fact]
    public void Discount_IsSavedWithoutArticleAndCategory()
    {
        var row = Row(new ProposedItem(new DraftItem("Preisvorteil", -0.20m, DraftItemKind.Discount), null, "", null, ArticleMatch.None));

        Assert.True(row.IsDiscount);
        Assert.False(row.IsArticle);
        Assert.Equal(new ReceiptItemInput("Preisvorteil", -0.20m, null, "", null, IsDiscount: true), row.ToInput());
        Assert.Null(row.HintText);
    }

    [Fact]
    public void Toggle_TurnsAnArticleIntoADiscount_AndBack_WithTheTextAsArticleName()
    {
        var changes = 0;
        var row = Row(Proposed(new DraftItem("Coupon", -0.50m), null, ArticleMatch.None), () => changes++);
        row.ArticleName = "";

        row.ToggleDiscountCommand.Execute(null);

        Assert.True(row.ToInput().IsDiscount);
        Assert.Equal(1, changes);

        row.ToggleDiscountCommand.Execute(null);

        Assert.Equal((false, "Coupon", (int?)3), (row.ToInput().IsDiscount, row.ToInput().ArticleName, row.ToInput().CategoryId));
    }

    [Fact]
    public void LoadedQuantity_KeepsTheStoredAmount_EvenWithDiscount()
    {
        var row = Row(Proposed(new DraftItem("Joghurt", 1.68m) { Quantity = 2, UnitPrice = 0.99m }));

        Assert.Equal(("2", "0,99", "1,68"), (row.QuantityText, row.UnitPriceText, row.AmountText));
    }

    [Fact]
    public void EmptyQuantity_IsSavedAsOnePiece_InvalidOnesAreRejected()
    {
        var row = Row(Proposed(new DraftItem("Brot", 2.50m), null, ArticleMatch.None));

        row.QuantityText = "";
        row.UnitPriceText = "";
        Assert.Equal(((decimal?)1m, (decimal?)2.50m), (row.ToInput().Quantity, row.ToInput().UnitPrice));
        row.QuantityText = "drei";
        Assert.Throws<DomainException>(row.ToInput);
        row.QuantityText = "0";
        Assert.Throws<DomainException>(row.ToInput);
    }

    [Fact]
    public void Hints_ExplainWhereTheCategoryComesFrom()
    {
        Assert.Equal("Bekannter Artikel", Row(Proposed(new DraftItem("Milch", 1m))).HintText);
        Assert.Equal("Übliche Kategorie bei Musterladen", Row(Proposed(new DraftItem("Milch", 1m), null, ArticleMatch.MerchantHistory)).HintText);
        Assert.Equal("Preis nicht lesbar – aus der Summe ergänzt, bitte prüfen",
            Row(Proposed(new DraftItem("Kaffee", 4.99m) { IsUncertain = true, AmountFromTotal = true }, null, ArticleMatch.None)).HintText);
        Assert.Null(Row(Proposed(new DraftItem("Tee", 2m), null, ArticleMatch.None)).HintText);
    }

    [Fact]
    public void AmountChanges_NotifyTheSum_AndInvalidAmountsAreRejected()
    {
        var changes = 0;
        var row = Row(null, () => changes++);

        row.Text = "Brötchen";
        row.AmountText = "abc";

        Assert.Equal(1, changes);
        Assert.Throws<DomainException>(row.ToInput);
        row.AmountText = "0,58";
        Assert.Equal(("Brötchen", 0.58m, (int?)null), (row.ToInput().ArticleName, row.ToInput().Amount, row.ToInput().ArticleId));
    }
}
