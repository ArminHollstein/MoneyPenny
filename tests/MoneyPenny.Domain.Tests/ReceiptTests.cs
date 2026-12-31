using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class ArticleKeyTests
{
    [Theory]
    [InlineData("JA! H-Milch 1,5% 1L", "JA H MILCH 1,5%")]
    [InlineData("JA H-MILCH 1,5% 1 L", "JA H MILCH 1,5%")]
    [InlineData("Bio Bananen 1kg", "BIO BANANEN")]
    [InlineData("Mineralwasser 6x1,5L", "MINERALWASSER")]
    [InlineData("Eier Bodenhaltung 10er", "EIER BODENHALTUNG")]
    [InlineData("Brötchen 4 Stk", "BROETCHEN")]
    [InlineData("Käse gerieben 200 g STK", "KAESE GERIEBEN")]
    [InlineData("  Apfel   Elstar  ", "APFEL ELSTAR")]
    [InlineData("Toastbrot 500.0G", "TOASTBROT")]
    public void Normalize_FoldsSpellingAndDropsPackageSize(string text, string expected) =>
        Assert.Equal(expected, ArticleKey.Normalize(text));

    [Theory]
    [InlineData("Milch 1,5%", "Milch 3,5%")]
    [InlineData("Cola 0,5L Zero", "Cola 0,5L")]
    public void Normalize_KeepsDistinguishingParts(string a, string b) =>
        Assert.NotEqual(ArticleKey.Normalize(a), ArticleKey.Normalize(b));

    [Theory]
    [InlineData("1L", "1L")]
    [InlineData("Pfand 0,25", "PFAND 0,25")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_KeepsFirstWordAndNakedNumbers(string? text, string expected) =>
        Assert.Equal(expected, ArticleKey.Normalize(text));
}

public class ReceiptTests
{
    private static readonly DateOnly Day = new(2026, 11, 28);

    [Fact]
    public void AddItem_NumbersPositionsAndSumsItems()
    {
        var receipt = Receipt.Create(" Musterladen ", Day, 7.47m);
        var milk = Article.Create("H-Milch 1,5% 1L", "MUSTERLADEN", 3);

        receipt.AddItem("H-MILCH 1,5% 1L", 1.09m, milk, quantity: 1, unitPrice: 1.09m);
        receipt.AddItem("Bananen", 2.38m);
        receipt.AddItem("Pfand", -0.25m);

        Assert.Equal("Musterladen", receipt.Merchant);
        Assert.Equal([1, 2, 3], receipt.Items.Select(i => i.Position));
        Assert.Same(milk, receipt.Items[0].Article);
        Assert.Equal(3.22m, receipt.ItemsTotal);
        Assert.Equal(4.25m, receipt.Difference);
    }

    [Fact]
    public void Discount_HasNoArticle_AndTakesTheCategoryOfThePositionAbove()
    {
        var receipt = Receipt.Create("Musterladen", Day, 4.00m);
        receipt.AddDiscount("Coupon", -0.10m);
        receipt.AddItem("Feta", 1.99m, Article.Create("Feta", "MUSTERLADEN", 3));
        receipt.AddDiscount(" Preisvorteil ", -0.20m);
        receipt.AddItem("Seife", 1.50m, Article.Create("Seife", "MUSTERLADEN", 5));
        receipt.AddItem("Tüte", 0.20m);
        receipt.AddDiscount("Rabatt", -0.05m);

        var discount = receipt.Items[2];
        Assert.Equal((ReceiptItemKind.Discount, "Preisvorteil", 3, (Article?)null), (discount.Kind, discount.Text, discount.Position, discount.Article));
        Assert.Equal(
            [new(-0.10m, null), new(1.99m, 3), new(-0.20m, 3), new(1.50m, 5), new(0.20m, null), new ReceiptLine(-0.05m, null)],
            receipt.Lines());
        Assert.Equal((-0.20m, 0m, 0m), (receipt.DiscountBelow(receipt.Items[1]), receipt.DiscountBelow(receipt.Items[3]), receipt.DiscountBelow(receipt.Items[0])));
        Assert.Equal(-0.05m, receipt.DiscountBelow(receipt.Items[4]));
    }

    [Fact]
    public void AddImage_NumbersPagesAndRejectsEmptyData()
    {
        var receipt = Receipt.Create("Musterladen", Day, 1m);

        receipt.AddImage([1, 2, 3], "image/jpeg");
        receipt.AddImage([4], "image/jpeg");

        Assert.Equal([1, 2], receipt.Images.Select(i => i.Page));
        Assert.Throws<DomainException>(() => receipt.AddImage([], "image/jpeg"));
    }

    [Fact]
    public void Article_KeepsKeyWhenRenamed_AndNeedsAName()
    {
        var article = Article.Create("JA! H-Milch 1,5% 1L", " ", 3);

        article.Rename("Haltbare Milch");

        Assert.Equal(("Haltbare Milch", "JA H MILCH 1,5%", (string?)null), (article.Name, article.Key, article.MerchantKey));
        Assert.Throws<DomainException>(() => Article.Create("  ", null, null));
        Assert.Throws<DomainException>(() => article.Rename(""));
    }
}

public class ReceiptSplitBuilderTests
{
    private const int Lebensmittel = 1, Drogerie = 2;

    [Fact]
    public void Build_OneLinePerPosition_InReceiptOrder_WithExpenseSign()
    {
        var splits = ReceiptSplitBuilder.Build(
            [new(1.09m, Lebensmittel), new(3.95m, Drogerie), new(2.38m, Lebensmittel), new(0.50m, null)], -7.92m);

        Assert.Equal([new SplitLine(-1.09m, Lebensmittel), new SplitLine(-3.95m, Drogerie), new SplitLine(-2.38m, Lebensmittel),
            new SplitLine(-0.50m, null)], splits);
    }

    [Fact]
    public void Build_PutsDifferenceToTransactionIntoUncategorizedLine()
    {
        var splits = ReceiptSplitBuilder.Build([new(10m, Lebensmittel)], -12m);

        Assert.Equal([new SplitLine(-10m, Lebensmittel), new SplitLine(-2m, null, ReceiptSplitBuilder.DeviationNote)], splits);
        Assert.Equal(-12m, splits.Sum(s => s.Amount));
    }

    [Fact]
    public void Build_KeepsDiscountsAndDepositReturnsAsOwnLines_AndDropsZeroPositions()
    {
        var splits = ReceiptSplitBuilder.Build([new(5m, Lebensmittel), new(-0.25m, Lebensmittel), new(0m, Drogerie), new(1m, Drogerie)], -5.75m);

        Assert.Equal([new SplitLine(-5m, Lebensmittel), new SplitLine(0.25m, Lebensmittel), new SplitLine(-1m, Drogerie)], splits);
    }

    [Fact]
    public void MatchPositions_MapsLinesToPositions_SkippingZeroPositions_AndMarksTheDeviationLine()
    {
        decimal[] positions = [5m, 0m, 1m];
        var splits = ReceiptSplitBuilder.Build(positions.Select(a => new ReceiptLine(a, Lebensmittel)), -7m);

        Assert.Equal([0, 2, null], ReceiptSplitBuilder.MatchPositions(positions, splits, -7m));
    }

    [Fact]
    public void MatchPositions_IsNullForSplitsGroupedByCategory()
    {
        decimal[] positions = [1m, 2m, 3m];
        SplitLine[] grouped = [new(-4m, Lebensmittel), new(-2m, Drogerie)];

        Assert.Null(ReceiptSplitBuilder.MatchPositions(positions, grouped, -6m));
        Assert.Null(ReceiptSplitBuilder.MatchPositions([], [new SplitLine(-6m, null)], -6m));
    }

    [Fact]
    public void Build_WithoutItems_KeepsTheWholeAmountUncategorized()
    {
        Assert.Equal([new SplitLine(-9.99m, null)], ReceiptSplitBuilder.Build([], -9.99m));
    }

    [Fact]
    public void Build_RefundReceipt_KeepsPositiveSign()
    {
        Assert.Equal([new SplitLine(3m, Lebensmittel)], ReceiptSplitBuilder.Build([new(3m, Lebensmittel)], 3m));
    }
}
