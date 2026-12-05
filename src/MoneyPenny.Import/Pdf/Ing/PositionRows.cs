using System.Text.RegularExpressions;
using MoneyPenny.Application.Investments.Documents;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>
/// Gemeinsames Layout von Depotauszug und Bestandsveränderung: je Wertpapier eine Zeile
/// "12 Stück Name …", einige Zeilen darunter "ISIN (WKN): DE0007037129 (703712)".
/// </summary>
internal static partial class PositionRows
{
    /// <summary>So viele Zeilen unter der Stück-Zeile wird nach der ISIN gesucht.</summary>
    private const int IsinLookahead = 6;

    public sealed record Row(decimal? Quantity, string Rest, DocumentSecurity? Security);

    public static IEnumerable<Row> Read(DocumentLines lines)
    {
        var all = lines.All;
        for (var i = 0; i < all.Count; i++)
        {
            if (RowPattern().Match(all[i]) is not { Success: true } match)
            {
                continue;
            }
            var rest = match.Groups["rest"].Value;
            var quantity = match.Groups["qty"].Success ? GermanNumber.Parse(match.Groups["qty"].Value) : null;
            var security = all.Skip(i + 1).Take(IsinLookahead)
                .Select(l => DocumentLines.SecurityIn(l, NameOf(rest)))
                .FirstOrDefault(s => s is not null);
            yield return new Row(quantity, rest, security);
        }
    }

    /// <summary>Wertpapiername: der Text bis zur ersten Zahl, Währung oder zum ersten Datum.</summary>
    public static string NameOf(string rest) => NameEnd().Split(rest, 2)[0].Trim();

    [GeneratedRegex(@"^(?:(?<qty>\d+(?:[.,]\d+)*)\s+)?Stück\s+(?<rest>.+)$")]
    private static partial Regex RowPattern();

    [GeneratedRegex(@"\s(?=-?\d+(?:[.,]\d+)*(?:\s|$)|(?:EUR|USD|CHF|GBP)\b)")]
    private static partial Regex NameEnd();
}
