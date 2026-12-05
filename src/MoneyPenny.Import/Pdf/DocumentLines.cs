using System.Globalization;
using System.Text.RegularExpressions;
using MoneyPenny.Application.Investments.Documents;

namespace MoneyPenny.Import.Pdf;

/// <summary>
/// Textzeilen eines Belegs mit Suchhilfen für das typische Layout deutscher Bankbelege:
/// Beschriftung links, Währung und Wert rechts daneben ("Kurswert EUR 527,75").
/// </summary>
internal sealed partial class DocumentLines(IReadOnlyList<string> lines)
{
    public IReadOnlyList<string> All { get; } = lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    public bool Contains(string text) => All.Any(l => l.Contains(text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Erste Zeile, die mit der Beschriftung beginnt (ganzes Wort, ohne Groß-/Kleinschreibung).</summary>
    public string? Line(string label) => Lines(label).FirstOrDefault();

    public IEnumerable<string> Lines(params string[] labels) =>
        All.Where(l => labels.Any(label => StartsWithWord(l, label)));

    /// <summary>Geldbetrag der ersten Zeile mit dieser Beschriftung.</summary>
    public decimal? Money(string label) => Line(label) is { } line ? LastMoney(line) : null;

    public DateOnly? Date(string label) => Line(label) is { } line ? FirstDate(line) : null;

    /// <summary>Wertpapier aus "ISIN (WKN) IE00B6R52259 (A1JMDF)" und der Zeile "Wertpapierbezeichnung".</summary>
    public DocumentSecurity? Security()
    {
        var index = All.ToList().FindIndex(l => StartsWithWord(l, "Wertpapierbezeichnung"));
        var name = index < 0 ? null : All[index]["Wertpapierbezeichnung".Length..].Trim();
        var details = index >= 0 && index + 1 < All.Count && IsShareDescription(All[index + 1]) ? All[index + 1] : null;
        return All.Select(l => SecurityIn(l, name)).FirstOrDefault(s => s is not null) is { } security
            ? security with { Details = details }
            : null;
    }

    /// <summary>Zweite Zeile einer Wertpapierbezeichnung, z. B. "Registered Shares USD (Acc) oN" oder "Inhaber-Aktien o.N.".</summary>
    private static bool IsShareDescription(string line) =>
        line.Contains("Shares", StringComparison.OrdinalIgnoreCase) || line.Contains("Aktien", StringComparison.OrdinalIgnoreCase)
        || line.Contains("Anteile", StringComparison.OrdinalIgnoreCase) || line.Contains("o.N", StringComparison.OrdinalIgnoreCase);

    /// <summary>Wertpapier aus einer ISIN-Zeile; ohne Namen dient die ISIN als Bezeichnung.</summary>
    public static DocumentSecurity? SecurityIn(string line, string? name) =>
        IsinPattern().Match(line) is { Success: true } match
            ? new DocumentSecurity(match.Groups["isin"].Value, NullIfEmpty(match.Groups["wkn"].Value),
                string.IsNullOrWhiteSpace(name) ? match.Groups["isin"].Value : name.Trim())
            : null;

    /// <summary>Depotnummer aus "Direkt-Depot Nr.: 1234567890" (fehlt, wenn geschwärzt).</summary>
    public string? DepotNumber() =>
        All.Select(l => DepotNumberPattern().Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;

    /// <summary>Belegdatum aus dem Kopf ("Datum: 16.11.2026").</summary>
    public DateOnly? DocumentDate() =>
        All.Select(l => DocumentDatePattern().Match(l)).FirstOrDefault(m => m.Success) is { } m ? ParseDate(m.Groups[1].Value) : null;

    public static bool StartsWithWord(string line, string label) =>
        line.StartsWith(label, StringComparison.OrdinalIgnoreCase)
        && (line.Length == label.Length || !char.IsLetterOrDigit(line[label.Length]));

    /// <summary>
    /// Letzter Geldbetrag einer Zeile (mit Komma und Nachkommastellen). Prozentsätze werden übersprungen,
    /// damit "Kapitalertragsteuer 25,00 % auf 100,00 EUR 25,00" den Steuerbetrag liefert.
    /// </summary>
    public static decimal? LastMoney(string line) =>
        MoneyPattern().Matches(line).Where(m => !IsPercent(line, m)).Select(m => GermanNumber.Parse(m.Value)).LastOrDefault();

    /// <summary>Erste Zahl einer Zeile, auch ganzzahlig oder mit vier Nachkommastellen ("42,2199").</summary>
    public static decimal? FirstNumber(string line) =>
        NumberPattern().Matches(line).Select(m => GermanNumber.Parse(m.Value)).FirstOrDefault(v => v is not null);

    /// <summary>Stückzahl aus "Nominale Stück 12,50000" oder "12 Stück RWE AG".</summary>
    public static decimal? Quantity(string line)
    {
        var match = QuantityPattern().Match(line);
        if (!match.Success)
        {
            return null;
        }
        var value = match.Groups["before"].Success ? match.Groups["before"].Value : match.Groups["after"].Value;
        return GermanNumber.Parse(value);
    }

    public static DateOnly? FirstDate(string line) => DatePattern().Match(line) is { Success: true } m ? ParseDate(m.Value) : null;

    /// <summary>Dreibuchstabige Währung einer Zeile (EUR, USD …).</summary>
    public static string? Currency(string line) => CurrencyPattern().Match(line) is { Success: true } m ? m.Value : null;

    private static bool IsPercent(string line, Match m)
    {
        var rest = line.AsSpan(m.Index + m.Length).TrimStart();
        return rest.Length > 0 && rest[0] == '%';
    }

    private static DateOnly? ParseDate(string text) =>
        DateOnly.TryParseExact(text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    [GeneratedRegex(@"ISIN\s*(?:\(WKN\))?:?\s*(?<isin>[A-Z]{2}[A-Z0-9]{9}\d)\s*\((?:WKN\s*)?(?<wkn>[A-Z0-9]{6})?\)")]
    private static partial Regex IsinPattern();

    [GeneratedRegex(@"Depot\s*Nr\.?:?\s*(\d{6,})", RegexOptions.IgnoreCase)]
    private static partial Regex DepotNumberPattern();

    [GeneratedRegex(@"^Datum:?\s*(\d{2}\.\d{2}\.\d{4})")]
    private static partial Regex DocumentDatePattern();

    [GeneratedRegex(@"(?<![\d.,])-?\d{1,3}(?:\.\d{3})*,\d{2,}(?![\d,])")]
    private static partial Regex MoneyPattern();

    [GeneratedRegex(@"(?<![\d.,])-?\d+(?:[.,]\d+)*(?![\d])")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"(?:(?<before>\d+(?:[.,]\d+)*)\s*Stück\b|Stück\s+(?<after>\d+(?:[.,]\d+)*))")]
    private static partial Regex QuantityPattern();

    [GeneratedRegex(@"\b\d{2}\.\d{2}\.\d{4}\b")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\b(?:EUR|USD|CHF|GBP|JPY|CAD|AUD|DKK|SEK|NOK)\b")]
    private static partial Regex CurrencyPattern();
}
