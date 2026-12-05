using System.Text.RegularExpressions;
using MoneyPenny.Application.Investments.Documents;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Depotauszug (Quartal oder Jahr): Bestand und Kurs je Wertpapier zum Stichtag.</summary>
internal sealed partial class IngDepotStatementParser : IIngDocumentParser
{
    public bool CanParse(DocumentLines lines) => lines.Contains("Depotauszug");

    public SecurityDocument Parse(DocumentLines lines)
    {
        var warnings = new List<string>();
        var statementDate = lines.All.Select(l => StatementDatePattern().Match(l)).FirstOrDefault(m => m.Success) is { } m
            ? DocumentLines.FirstDate(m.Value)
            : null;
        if (statementDate is null)
        {
            warnings.Add("Stichtag nicht lesbar.");
        }

        var holdings = new List<DocumentHolding>();
        foreach (var row in PositionRows.Read(lines))
        {
            if (row.Security is null || row.Quantity is not > 0)
            {
                warnings.Add($"{PositionRows.NameOf(row.Rest)}: {(row.Security is null ? "ISIN" : "Stückzahl")} nicht lesbar.");
                continue;
            }
            holdings.Add(new DocumentHolding(row.Security, row.Quantity.Value, PriceInEuro(row), MarketValue(row)));
        }

        var title = statementDate is { } date ? $"Depotauszug per {date:dd.MM.yyyy}" : "Depotauszug";
        return IngDocument.Create(SecurityDocumentKind.DepotStatement, title, lines, [], holdings, warnings) with { Date = statementDate };
    }

    /// <summary>Kurs der Zeile; in Fremdwährung notierte Positionen über den Kurswert in Euro.</summary>
    private static decimal? PriceInEuro(PositionRows.Row row)
    {
        var numbers = Numbers(row.Rest);
        if (numbers.Count == 0)
        {
            return null;
        }
        var euroQuote = DocumentLines.Currency(row.Rest) is null or "EUR";
        if (euroQuote)
        {
            return numbers[0];
        }
        return MarketValue(row) is { } value && row.Quantity is > 0 ? Math.Round(value / row.Quantity.Value, 8) : null;
    }

    private static decimal? MarketValue(PositionRows.Row row) => Numbers(row.Rest) is { Count: >= 2 } numbers ? numbers[^1] : null;

    private static List<decimal> Numbers(string rest)
    {
        var tail = rest[PositionRows.NameOf(rest).Length..];
        return NumberPattern().Matches(tail).Select(n => GermanNumber.Parse(n.Value)).OfType<decimal>().ToList();
    }

    [GeneratedRegex(@"(?:per|zum)\s+\d{2}\.\d{2}\.\d{4}")]
    private static partial Regex StatementDatePattern();

    [GeneratedRegex(@"-?\d+(?:[.,]\d+)*")]
    private static partial Regex NumberPattern();
}
