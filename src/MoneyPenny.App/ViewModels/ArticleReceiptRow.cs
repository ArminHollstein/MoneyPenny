using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Abstractions;

namespace MoneyPenny.App.ViewModels;

/// <summary>
/// Ein Bon, auf dem der gewählte Artikel steht. Steht der Artikel mehrmals auf demselben Bon, sind Menge und Betrag
/// zusammengezählt (Preis je Einheit von der ersten Position); Positionen ohne erkannte Menge zählen als 1 Stück (wie im
/// Bon-Dialog).
/// </summary>
public sealed record ArticleReceiptRow(int ReceiptId, DateOnly Date, string Merchant, decimal Quantity, decimal UnitPrice, decimal Amount,
    decimal Discount, decimal ReceiptTotal)
{
    public string DateText => Date.ToString("dd.MM.yyyy");
    public string QuantityText => Quantity.ToString("0.###", MoneyFormat.Culture);
    public string UnitPriceText => MoneyFormat.Format(UnitPrice);
    public string AmountText => MoneyFormat.Format(Amount);
    public string RowToolTip => $"Bon über {MoneyFormat.Format(ReceiptTotal)} – Bild und Positionen rechts";

    /// <summary>Bezahlter Betrag nach Rabatt; der Hinweis nennt den Rabatt, falls einer abgezogen ist.</summary>
    public string? AmountToolTip => Discount == 0 ? null : $"Nach Rabatt ({MoneyFormat.Format(Discount)})";

    /// <summary>Käufe je Bon zusammengefasst, jüngster Bon zuerst.</summary>
    public static IReadOnlyList<ArticleReceiptRow> From(IEnumerable<ArticlePurchase> purchases) => purchases
        .GroupBy(p => p.ReceiptId)
        .Select(g => new ArticleReceiptRow(g.Key, g.First().Date, g.First().Merchant, g.Sum(p => p.Quantity ?? 1m), g.First().UnitPrice,
            g.Sum(p => p.Amount), g.Sum(p => p.Discount), g.First().ReceiptTotal))
        .OrderByDescending(r => r.Date).ThenByDescending(r => r.ReceiptId)
        .ToList();
}
