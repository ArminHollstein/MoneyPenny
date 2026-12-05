using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Ein gescannter Kassenbon: Händler, Kaufdatum, Summe, Positionen und Bild. Beträge stehen wie auf dem Bon – Einkäufe
/// positiv, Pfand- oder Leergutrückgabe negativ. Optional mit der Bankbuchung verknüpft, die er nach Kategorien aufteilt.
/// </summary>
public class Receipt : Entity
{
    public string Merchant { get; set; } = "";
    public DateOnly PurchaseDate { get; set; }

    /// <summary>Summe laut Bon (Zeile „SUMME“), zur Kontrolle gegen die Positionen.</summary>
    public decimal Total { get; set; }

    public int? TransactionId { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<ReceiptItem> Items { get; private set; } = [];
    public List<ReceiptImage> Images { get; private set; } = [];

    public decimal ItemsTotal => Items.Sum(i => i.Amount);

    /// <summary>Summe laut Bon minus Summe der Positionen; 0, wenn alles erkannt ist.</summary>
    public decimal Difference => Total - ItemsTotal;

    public static Receipt Create(string merchant, DateOnly purchaseDate, decimal total) => new()
    {
        Merchant = merchant.Trim(),
        PurchaseDate = purchaseDate,
        Total = total,
        CreatedAt = DateTime.Now,
    };

    public ReceiptItem AddItem(string text, decimal amount, Article? article = null, decimal? quantity = null, decimal? unitPrice = null)
    {
        var item = new ReceiptItem
        {
            Position = NextPosition,
            Text = text.Trim(),
            Amount = amount,
            Quantity = quantity,
            UnitPrice = unitPrice,
            Article = article,
            ArticleId = article?.Id is > 0 ? article.Id : null,
        };
        Items.Add(item);
        return item;
    }

    /// <summary>Rabattzeile („Preisvorteil“, „Coupon“) als eigene Position, ohne Artikel; sie zählt zur Position darüber.</summary>
    public ReceiptItem AddDiscount(string text, decimal amount)
    {
        var item = new ReceiptItem { Position = NextPosition, Text = text.Trim(), Amount = amount, Kind = ReceiptItemKind.Discount };
        Items.Add(item);
        return item;
    }

    private int NextPosition => Items.Count == 0 ? 1 : Items.Max(i => i.Position) + 1;

    /// <summary>Summe der Rabattzeilen direkt unter dieser Position (negativ), 0 ohne Rabatt – für die Ausgaben je Artikel.</summary>
    public decimal DiscountBelow(ReceiptItem item) => Items.OrderBy(i => i.Position)
        .SkipWhile(i => i != item).Skip(1)
        .TakeWhile(i => i.Kind == ReceiptItemKind.Discount)
        .Sum(i => i.Amount);

    /// <summary>
    /// Betrag und Kategorie je Position für die Aufteilung der Buchung. Ein Rabatt übernimmt die Kategorie der Position darüber,
    /// damit die Summe je Kategorie stimmt; steht er ganz oben, bleibt er ohne Kategorie.
    /// </summary>
    public IReadOnlyList<ReceiptLine> Lines()
    {
        var lines = new List<ReceiptLine>();
        int? above = null;
        foreach (var item in Items.OrderBy(i => i.Position))
        {
            if (item.Kind != ReceiptItemKind.Discount)
            {
                above = item.Article?.CategoryId;
            }
            lines.Add(new ReceiptLine(item.Amount, above));
        }
        return lines;
    }

    /// <summary>Beim Bearbeiten eines gespeicherten Bons: alle Positionen werden durch die bestätigten ersetzt.</summary>
    public void RemoveAllItems() => Items.Clear();

    public void AddImage(byte[] data, string mediaType)
    {
        if (data.Length == 0)
        {
            throw new DomainException("Das Bild des Kassenbons ist leer.");
        }
        Images.Add(new ReceiptImage { Page = Images.Count + 1, Data = data, MediaType = mediaType });
    }
}

public enum ReceiptItemKind
{
    /// <summary>Ware oder Pfand, mit Artikel.</summary>
    Article = 0,

    /// <summary>Rabatt zur Position darüber (negativ, ohne Artikel). Bons vor dieser Unterscheidung haben ihn schon abgezogen.</summary>
    Discount = 1,
}

/// <summary>
/// Eine Zeile des Bons. <see cref="Amount"/> ist der Betrag der Zeile wie gedruckt; ein Rabatt ist eine eigene Zeile
/// (<see cref="ReceiptItemKind.Discount"/>). Bei Bons von vor dieser Unterscheidung ist er im Betrag schon abgezogen.
/// </summary>
public class ReceiptItem : Entity
{
    public int ReceiptId { get; set; }

    /// <summary>Reihenfolge auf dem Bon, ab 1.</summary>
    public int Position { get; set; }

    /// <summary>Text der Zeile wie erkannt, z. B. „JA H-MILCH 1,5% 1L“.</summary>
    public string Text { get; set; } = "";

    public decimal? Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal Amount { get; set; }

    public ReceiptItemKind Kind { get; set; }

    public int? ArticleId { get; set; }
    public Article? Article { get; set; }

    /// <summary>Preis je Stück bzw. kg für den Preisverlauf: Einzelpreis laut Bon, sonst Betrag ÷ Menge, sonst der Betrag.</summary>
    public decimal UnitPriceOrAmount =>
        UnitPrice ?? (Quantity is > 0 and var quantity ? Math.Round(Amount / quantity, 2, MidpointRounding.AwayFromZero) : Amount);
}

/// <summary>Bild oder PDF des Bons; eigene Tabelle, damit Listen den Bon ohne Bild laden. Mehrere Seiten bei langen Bons.</summary>
public class ReceiptImage : Entity
{
    public int ReceiptId { get; set; }
    public int Page { get; set; }

    /// <summary>z. B. <c>image/jpeg</c> oder <c>application/pdf</c>.</summary>
    public string MediaType { get; set; } = "";

    public byte[] Data { get; set; } = [];
}
