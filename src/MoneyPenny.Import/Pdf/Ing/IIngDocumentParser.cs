using MoneyPenny.Application.Investments.Documents;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Strategie für eine Belegart der ING (Abrechnung, Ertragsabrechnung, Depotauszug …).</summary>
internal interface IIngDocumentParser
{
    bool CanParse(DocumentLines lines);

    SecurityDocument Parse(DocumentLines lines);
}

/// <summary>Gemeinsame Bausteine der ING-Parser.</summary>
internal static class IngDocument
{
    public static readonly string[] TaxLabels = ["Kapitalertragsteuer", "Solidaritätszuschlag", "Kirchensteuer", "Finanztransaktionssteuer"];

    public static SecurityDocument Create(SecurityDocumentKind kind, string title, DocumentLines lines,
        IReadOnlyList<DocumentTransaction> transactions, IReadOnlyList<DocumentHolding> holdings, IReadOnlyList<string> warnings) =>
        new(kind, title, lines.DocumentDate(), lines.DepotNumber(), transactions, holdings, warnings);

    /// <summary>Summe der Beträge aller Zeilen mit diesen Beschriftungen, in Euro umgerechnet.</summary>
    public static decimal Sum(DocumentLines lines, IEnumerable<string> labels, decimal? exchangeRate = null) =>
        lines.Lines([.. labels]).Sum(l => InEuro(l, exchangeRate) ?? 0);

    /// <summary>
    /// Betrag einer Zeile in Euro: Zeilen in Euro (oder ohne Währung) direkt, Fremdwährung über den Devisenkurs
    /// des Belegs ("Devisenkurs EUR / USD 1,0876" = USD je Euro).
    /// </summary>
    public static decimal? InEuro(string line, decimal? exchangeRate)
    {
        if (DocumentLines.LastMoney(line) is not { } amount)
        {
            return null;
        }
        var currency = DocumentLines.Currency(line);
        if (currency is null or "EUR")
        {
            return amount;
        }
        return exchangeRate is > 0 ? Math.Round(amount / exchangeRate.Value, 2, MidpointRounding.AwayFromZero) : null;
    }

    /// <summary>Unter mehreren Zeilen gleicher Beschriftung bevorzugt die in Euro (z. B. "Kurswert USD …" und "Kurswert EUR …").</summary>
    public static decimal? EuroAmount(DocumentLines lines, string label, decimal? exchangeRate)
    {
        var candidates = lines.Lines(label).ToList();
        var euro = candidates.FirstOrDefault(l => DocumentLines.Currency(l) == "EUR");
        return euro is not null ? DocumentLines.LastMoney(euro) : candidates.Select(l => InEuro(l, exchangeRate)).FirstOrDefault(v => v is not null);
    }

    public static decimal? ExchangeRate(DocumentLines lines) =>
        lines.Line("Devisenkurs") is { } line ? DocumentLines.FirstNumber(line["Devisenkurs".Length..]) : null;

    /// <summary>Endbetrag mit Vorzeichen: "zu Ihren Lasten" negativ, "zu Ihren Gunsten" positiv.</summary>
    public static decimal? SignedTotal(DocumentLines lines, string label) =>
        lines.Line(label) is { } line && DocumentLines.LastMoney(line) is { } amount
            ? line.Contains("Lasten", StringComparison.OrdinalIgnoreCase) ? -amount : amount
            : null;

    /// <summary>Die Bank druckt den verrechneten Betrag negativ ("-7,90 EUR"); gespeichert wird der Verbrauch positiv.</summary>
    public static decimal? ExemptionUsed(DocumentLines lines) => lines.Money("Mit Sparer-Pauschbetrag verrechnet") is { } amount ? Math.Abs(amount) : null;

    public static string Money(decimal value) => value.ToString("#,##0.00 €", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
}
