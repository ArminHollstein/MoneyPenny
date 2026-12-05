using System.Globalization;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.SampleData;

/// <summary>
/// Kassenbons der letzten sechs Monate: Supermarkt-Einkäufe (LIDL, REWE) mit verknüpfter, nach Kategorien aufgeteilter Buchung,
/// Artikeln mit steigendem Preis (Preisverlauf), Menge und Gewicht, Rabattzeilen und Pfand; Bäckerei-Bons bar bezahlt und nur
/// abgelegt, dafür mit eigenem Bon-Format; der jüngste Einkauf als Vormerkung mit Bon.
/// </summary>
internal sealed partial class SampleDataBuilder
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Artikel wie auf dem Bon; <see cref="YearlyIncrease"/> lässt den Preis über die Monate steigen.</summary>
    private sealed record SampleArticle(string Name, string Text, string Category, decimal Price, bool PerKg = false, decimal YearlyIncrease = 0,
        int MaxCount = 1, bool WithDeposit = false);

    private static readonly SampleArticle[] Groceries =
    [
        new("Vollmilch 1,5%", "H-MILCH 1,5% 1L", "Supermarkt", 0.99m, YearlyIncrease: 0.12m, MaxCount: 3),
        new("Butter", "MARKENBUTTER 250G", "Supermarkt", 1.99m, YearlyIncrease: 0.30m),
        new("Eier", "BIO EIER 10ER", "Supermarkt", 3.29m),
        new("Bananen", "BANANEN", "Supermarkt", 1.29m, PerKg: true),
        new("Äpfel Elstar", "AEPFEL ELSTAR", "Supermarkt", 2.49m, PerKg: true),
        new("Gouda", "GOUDA SCHEIBEN", "Supermarkt", 2.19m),
        new("Spaghetti", "SPAGHETTI 500G", "Supermarkt", 0.89m, MaxCount: 2),
        new("Kaffee", "KAFFEE BOHNE 1KG", "Getränke", 12.99m, YearlyIncrease: 2.40m),
        new("Mineralwasser", "MINERALWASSER 6X1,5L", "Getränke", 2.94m, WithDeposit: true),
        new("Zahnpasta", "ZAHNCREME", "Drogerie", 1.45m),
        new("Duschgel", "DUSCHGEL", "Drogerie", 1.95m),
    ];

    private static readonly SampleArticle[] Bakery =
    [
        new("Brötchen", "BROETCHEN", "Bäckerei", 0.45m, MaxCount: 6),
        new("Vollkornbrot", "VOLLKORNBROT", "Bäckerei", 3.40m),
        new("Butterbrezel", "BUTTERBREZEL", "Bäckerei", 1.60m, MaxCount: 2),
    ];

    private const string DepositText = "PFAND";

    private readonly Dictionary<string, Article> _articles = [];

    private async Task AddReceiptsAsync()
    {
        Db.ReceiptProfiles.Add(ReceiptProfile.Create("Backstube Muster", ["Backstube Muster"], noiseLabels: ["Treuekarte"]));

        var linked = new List<(Receipt Receipt, Transaction Transaction)>();
        var first = Today.AddMonths(-6);
        var number = 0;
        for (var date = first; date <= Today.AddDays(-3); date = date.AddDays(_random.Next(9, 15)))
        {
            var merchant = number++ % 2 == 0 ? "LIDL Filiale" : "REWE Markt";
            linked.Add(GroceryReceipt(merchant, date, first, pending: false));
        }
        linked.Add(GroceryReceipt("REWE Markt", Today.AddDays(-2), first, pending: true));
        for (var date = first.AddDays(5); date <= Today; date = date.AddDays(_random.Next(18, 30)))
        {
            BakeryReceipt(date);
        }

        await Db.SaveChangesAsync();   // erst danach haben die Buchungen ihre Ids
        foreach (var (receipt, transaction) in linked)
        {
            receipt.TransactionId = transaction.Id;
        }
    }

    /// <summary>Einkauf mit 5 bis 8 Artikeln; die Buchung auf dem Girokonto ist nach den Artikelkategorien aufgeteilt.</summary>
    private (Receipt, Transaction) GroceryReceipt(string merchant, DateOnly date, DateOnly first, bool pending)
    {
        var receipt = Receipt.Create(merchant, date, 0m);
        var discountLabel = merchant.StartsWith("LIDL", StringComparison.Ordinal) ? "Preisvorteil" : "Rabatt";
        foreach (var article in Groceries.OrderBy(_ => _random.Next()).Take(_random.Next(5, 9)))
        {
            AddArticle(receipt, article, date, first);
            if (_random.Next(4) == 0 && receipt.Items[^1].Amount > 1m)
            {
                receipt.AddDiscount(discountLabel, -Math.Round(0.10m * _random.Next(2, 6), 2));
            }
            if (article.WithDeposit)
            {
                receipt.AddItem(DepositText, 1.50m, ArticleFor(new SampleArticle("Pfand", DepositText, "Getränke", 0.25m)));
            }
        }
        receipt.Total = receipt.ItemsTotal;
        receipt.AddImage(ReceiptImage.Render(BonText(receipt, merchant.ToUpperInvariant(), "Kartenzahlung")), "image/png");
        Db.Receipts.Add(receipt);

        var transaction = Transaction.Create(_checking.Id, date, -receipt.Total, merchant, pending ? "Kassenbon" : "Kartenzahlung");
        transaction.SetAmountAndSplits(-receipt.Total, ReceiptSplitBuilder.Build(receipt.Lines(), -receipt.Total));
        if (pending)
        {
            transaction.MarkPending();
        }
        Db.Transactions.Add(transaction);
        return (receipt, transaction);
    }

    /// <summary>Bar bezahlt, daher ohne Buchung – nur abgelegt. Erkannt über das eigene Format „Backstube Muster“.</summary>
    private void BakeryReceipt(DateOnly date)
    {
        var receipt = Receipt.Create("Backstube Muster", date, 0m);
        foreach (var article in Bakery.Where(_ => _random.Next(3) > 0).DefaultIfEmpty(Bakery[0]))
        {
            AddArticle(receipt, article, date, date);
        }
        receipt.Total = receipt.ItemsTotal;
        receipt.AddImage(ReceiptImage.Render(BonText(receipt, "BACKSTUBE MUSTER", "Bar")), "image/png");
        Db.Receipts.Add(receipt);
    }

    private void AddArticle(Receipt receipt, SampleArticle article, DateOnly date, DateOnly first)
    {
        var months = (date.Year - first.Year) * 12 + date.Month - first.Month;
        var unitPrice = Math.Round(article.Price + article.YearlyIncrease * months / 12m, 2);
        var quantity = article.PerKg ? Math.Round(0.4m + (decimal)_random.NextDouble(), 3) : _random.Next(1, article.MaxCount + 1);
        receipt.AddItem(article.Text, Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero), ArticleFor(article), quantity, unitPrice);
    }

    /// <summary>Ein Artikel je Bontext, händlerübergreifend – so zeigt der Preisverlauf Käufe bei LIDL und REWE zusammen.</summary>
    private Article ArticleFor(SampleArticle sample)
    {
        if (!_articles.TryGetValue(sample.Text, out var article))
        {
            article = Article.Create(sample.Text, null, Id(sample.Category));
            article.Rename(sample.Name);
            Db.Articles.Add(article);
            _articles[sample.Text] = article;
        }
        return article;
    }

    /// <summary>Text des Bons wie gedruckt: Kopf, Positionen mit Menge bzw. Gewicht, Summe, Zahlart, Datum.</summary>
    private List<BonLine> BonText(Receipt receipt, string header, string payment)
    {
        var lines = new List<BonLine> { new(header, Centered: true), new("Musterstraße 1, 12345 Beispielstadt", Centered: true), new(""), new("", "EUR") };
        foreach (var item in receipt.Items.OrderBy(i => i.Position))
        {
            if (item.Kind == ReceiptItemKind.Discount)
            {
                lines.Add(new BonLine("  " + item.Text, Money(item.Amount)));
                continue;
            }
            var perKg = item.Quantity is { } q && q != Math.Truncate(q);
            if (perKg)
            {
                lines.Add(new BonLine(item.Text));
                lines.Add(new BonLine($"  {item.Quantity!.Value.ToString("0.000", German)} kg x {Money(item.UnitPrice!.Value)} EUR/kg", Money(item.Amount) + " A"));
                continue;
            }
            if (item.Quantity is > 1)
            {
                lines.Add(new BonLine($"  {item.Quantity.Value:0} x {Money(item.UnitPrice!.Value)}"));
            }
            lines.Add(new BonLine(item.Text, Money(item.Amount) + (item.Text == DepositText ? " B" : " A")));
        }
        lines.Add(new BonLine("----------------------------------------"));
        lines.Add(new BonLine("SUMME", Money(receipt.Total)));
        lines.Add(new BonLine(payment, Money(receipt.Total)));
        lines.Add(new BonLine(""));
        lines.Add(new BonLine(receipt.PurchaseDate.ToString("dd.MM.yyyy", German) + $" {_random.Next(8, 20):00}:{_random.Next(0, 60):00}", Centered: true));
        lines.Add(new BonLine("Vielen Dank für Ihren Einkauf!", Centered: true));
        return lines;
    }

    private static string Money(decimal amount) => amount.ToString("0.00", German);
}
