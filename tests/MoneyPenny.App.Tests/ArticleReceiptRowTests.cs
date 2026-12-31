using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.App.Tests;

/// <summary>Bons eines Artikels auf der Artikelseite und die Zeilen der Bon-Vorschau.</summary>
public class ArticleReceiptRowTests
{
    private static readonly DateOnly Day = new(2026, 11, 28);

    [Fact]
    public void From_GroupsPurchasesPerReceipt_NewestFirst()
    {
        ArticlePurchase[] purchases =
        [
            new(1, ReceiptId: 10, Day.AddDays(-7), "Musterladen", 1.09m, null, 1.09m, ReceiptTotal: 12.50m),
            // Derselbe Artikel zweimal auf einem Bon, einmal mit Rabatt.
            new(1, ReceiptId: 11, Day, "Musterladen", 2.38m, 2m, 1.19m, ReceiptTotal: 30m),
            new(1, ReceiptId: 11, Day, "Musterladen", 0.89m, null, 1.19m, Discount: -0.30m, ReceiptTotal: 30m),
        ];

        var rows = ArticleReceiptRow.From(purchases);

        Assert.Equal([11, 10], rows.Select(r => r.ReceiptId));
        Assert.Equal((3m, 3.27m, -0.30m, 30m, 1.19m), (rows[0].Quantity, rows[0].Amount, rows[0].Discount, rows[0].ReceiptTotal, rows[0].UnitPrice));
        Assert.NotNull(rows[0].AmountToolTip);
        Assert.Equal((1m, (string?)null), (rows[1].Quantity, rows[1].AmountToolTip));
    }

    [Fact]
    public void PreviewLine_ShowsArticleNameOnlyIfDifferent_AndQuantityOnlyIfNotOne()
    {
        var renamed = new ReceiptPreviewLine(new ReceiptViewLine("JA H-MILCH 1,5% 1L", 1, "Milch 1,5%", 2m, 2.38m, false), IsHighlighted: true);
        var same = new ReceiptPreviewLine(new ReceiptViewLine("Seife", 2, "SEIFE", 1m, 2m, false), IsHighlighted: false);
        var discount = new ReceiptPreviewLine(new ReceiptViewLine("Preisvorteil", null, "", null, -0.30m, true), IsHighlighted: false);

        Assert.Equal(("Milch 1,5%", "2 ×"), (renamed.ArticleName, renamed.QuantityText));
        Assert.Equal(((string?)null, (string?)null), (same.ArticleName, same.QuantityText));
        Assert.Equal(((string?)null, true), (discount.ArticleName, discount.IsDiscount));
    }
}
