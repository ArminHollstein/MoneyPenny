namespace MoneyPenny.Mcp.Tools;

/// <summary>Ein Preis im Verlauf eines Artikels: Kaufdatum laut Bon, Preis je Stück bzw. kg, Händler maskiert.</summary>
internal sealed record ArticlePricePoint(DateOnly Date, decimal UnitPrice, string Merchant);

/// <summary>
/// Ausgaben für einen Artikel aus den Kassenbons. <see cref="Spent"/> ist die Summe der Bonbeträge (Einkäufe positiv),
/// Preise je Stück bzw. kg mit Rabatt. <see cref="PriceHistory"/> nur, wenn wenige Artikel ausgewählt sind.
/// </summary>
internal sealed record ArticleSpending(
    string Article,
    string Category,
    IReadOnlyList<string> Merchants,
    int Purchases,
    decimal Spent,
    decimal FirstUnitPrice,
    decimal LastUnitPrice,
    decimal AverageUnitPrice,
    DateOnly LastPurchase,
    IReadOnlyList<ArticlePricePoint>? PriceHistory);

/// <summary>Ergebnis von <c>article_spending</c>; <see cref="Count"/> und <see cref="TotalSpent"/> gelten für alle Treffer.</summary>
internal sealed record ArticleSpendingResult(DateOnly From, DateOnly To, int Count, decimal TotalSpent, bool Truncated,
    IReadOnlyList<ArticleSpending> Articles);
