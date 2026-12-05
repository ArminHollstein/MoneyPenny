using System.Text.RegularExpressions;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Wertpapierabrechnung Kauf (auch aus Sparplan) und Verkauf.</summary>
internal sealed partial class IngTradeParser : IIngDocumentParser
{
    private static readonly string[] FeeLabels =
    [
        "Provision", "Handelsplatzgebühr", "Börsengebühr", "Handelsentgelt", "Transaktionsentgelt", "Fremde Spesen",
        "Maklercourtage", "Courtage", "Ausgabeaufschlag", "Übertragungsgebühr",
    ];

    public bool CanParse(DocumentLines lines) => lines.Lines("Wertpapierabrechnung").Any();

    public SecurityDocument Parse(DocumentLines lines)
    {
        var title = lines.Line("Wertpapierabrechnung")!["Wertpapierabrechnung".Length..].Trim();
        var isSell = title.Contains("Verkauf", StringComparison.OrdinalIgnoreCase);
        var kind = isSell ? SecurityDocumentKind.Sell : SecurityDocumentKind.Buy;
        var warnings = new List<string>();

        var security = lines.Security();
        var quantity = lines.Line("Nominale") is { } nominal ? DocumentLines.Quantity(nominal) : null;
        var date = lines.Date("Ausführungstag") ?? lines.Date("Schlusstag") ?? lines.DocumentDate();
        var rate = IngDocument.ExchangeRate(lines);
        var volume = IngDocument.EuroAmount(lines, "Kurswert", rate);
        var price = PriceInEuro(lines, quantity, volume, rate);

        AddMissing(warnings, security is null, "ISIN");
        AddMissing(warnings, quantity is not > 0, "Stückzahl");
        AddMissing(warnings, price is not > 0, "Kurs");
        AddMissing(warnings, date is null, "Ausführungstag");
        if (security is null || quantity is not > 0 || price is not > 0 || date is null)
        {
            return IngDocument.Create(kind, title, lines, [], [], warnings);
        }

        var transaction = new DocumentTransaction(
            isSell ? SecurityTransactionType.Sell : SecurityTransactionType.Buy,
            security,
            date.Value,
            quantity.Value,
            price.Value,
            Amount: 0,
            IngDocument.Sum(lines, FeeLabels, rate),
            IngDocument.Sum(lines, IngDocument.TaxLabels, rate),
            IngDocument.ExemptionUsed(lines),
            IngDocument.SignedTotal(lines, "Endbetrag"),
            lines.Date("Valuta"),
            lines.All.Select(l => OrderNumberPattern().Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value,
            title.Contains("Sparplan", StringComparison.OrdinalIgnoreCase));

        CheckTotal(transaction, warnings);
        return IngDocument.Create(kind, title, lines, [transaction], [], warnings);
    }

    /// <summary>
    /// Kurs in Euro. Bei Fremdwährung oder Rundungsabweichung wird er aus dem Kurswert abgeleitet, damit
    /// Stück × Kurs auf den Cent den Kurswert der Abrechnung ergibt.
    /// </summary>
    private static decimal? PriceInEuro(DocumentLines lines, decimal? quantity, decimal? volume, decimal? rate)
    {
        decimal? price = null;
        if (lines.Line("Kurs") is { } line && DocumentLines.FirstNumber(line["Kurs".Length..]) is { } quoted)
        {
            var currency = DocumentLines.Currency(line);
            price = currency is null or "EUR" ? quoted : rate is > 0 ? quoted / rate.Value : null;
        }

        if (quantity is > 0 && volume is > 0
            && (price is null || Math.Round(quantity.Value * price.Value, 2, MidpointRounding.AwayFromZero) != volume))
        {
            price = Math.Round(volume.Value / quantity.Value, 8);
        }
        return price;
    }

    private static void CheckTotal(DocumentTransaction t, List<string> warnings)
    {
        if (t.CashAmount is not { } total)
        {
            warnings.Add("Endbetrag nicht lesbar – die Buchung wird aus Kurswert, Gebühren und Steuern berechnet.");
            return;
        }
        var volume = Math.Round(t.Quantity * t.Price, 2, MidpointRounding.AwayFromZero);
        var expected = t.Type == SecurityTransactionType.Buy ? -(volume + t.Fees + t.Taxes) : volume - t.Fees - t.Taxes;
        if (expected != total)
        {
            warnings.Add($"Endbetrag laut Beleg {IngDocument.Money(total)}, berechnet {IngDocument.Money(expected)} – bitte Gebühren und Steuern prüfen.");
        }
    }

    private static void AddMissing(List<string> warnings, bool missing, string field)
    {
        if (missing)
        {
            warnings.Add($"{field} nicht lesbar.");
        }
    }

    [GeneratedRegex(@"^Ordernummer\s+(\d[\d.]*)")]
    private static partial Regex OrderNumberPattern();
}
