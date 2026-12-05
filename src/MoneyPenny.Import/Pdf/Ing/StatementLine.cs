using System.Globalization;
using System.Text.RegularExpressions;
using MoneyPenny.Application.Importing;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>
/// Eine Zeile eines PDF-Kontoauszugs: Text links und – getrennt nach Position – der Betrag aus der rechten Spalte.
/// Die Trennung nach Position verhindert, dass eine Zahl im Verwendungszweck als Betrag gelesen wird.
/// </summary>
internal sealed partial record StatementLine(string Text, string? Amount = null)
{
    public static StatementLine From(IReadOnlyList<(string Text, double Left)> words, double amountColumnStart)
    {
        if (words.Count > 1 && words[^1] is var last && last.Left >= amountColumnStart && MoneyPattern().IsMatch(last.Text))
        {
            return new StatementLine(Join(words.Take(words.Count - 1)), last.Text);
        }
        return new StatementLine(Join(words));
    }

    public decimal? AmountValue => Amount is null ? null : GermanNumber.Parse(Amount);

    /// <summary>Datum am Zeilenanfang ("01.12.2023 Lastschrift …").</summary>
    public DateOnly? LeadingDate =>
        Text.Length >= 10 && DateOnly.TryParseExact(Text[..10], "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        && (Text.Length == 10 || Text[10] == ' ')
            ? date
            : null;

    /// <summary>Text ohne führendes Datum.</summary>
    public string TextAfterDate => LeadingDate is null ? Text : Text[10..].Trim();

    public bool StartsWith(string label) => DocumentLines.StartsWithWord(TextAfterDate, label);

    /// <summary>IBAN aus "IBAN DE12 5001 0517 1234 5678 90" (auch mit nachfolgender Kontonummer).</summary>
    public string? Iban() =>
        IbanPattern().Match(Text) is { Success: true } m ? m.Groups[1].Value.Replace(" ", "") : null;

    private static string Join(IEnumerable<(string Text, double Left)> words) => string.Join(' ', words.Select(w => w.Text)).Trim();

    [GeneratedRegex(@"^-?\d{1,3}(?:\.\d{3})*,\d{2}$")]
    private static partial Regex MoneyPattern();

    [GeneratedRegex(@"^IBAN:?\s+([A-Z]{2}\d{2}(?: ?[0-9A-Z]{1,4}){3,8})\b")]
    private static partial Regex IbanPattern();
}

/// <summary>Buchungen eines Kontos mit fortgeschriebenem Saldo; prüft das Ergebnis gegen den neuen Saldo des Auszugs.</summary>
internal static class StatementAccountBuilder
{
    public static PdfStatementAccount Build(string? iban, decimal? opening, decimal? closing, IReadOnlyList<StatementRow> rows)
    {
        if (opening is null)
        {
            return new PdfStatementAccount(iban, rows);
        }

        var balance = opening.Value;
        var result = new List<StatementRow>();
        foreach (var row in rows)
        {
            if (row.IsValid)
            {
                balance += row.Amount!.Value;
                result.Add(row with { Balance = balance });
            }
            else
            {
                result.Add(row);
            }
        }
        if (closing is { } expected && expected != balance)
        {
            result.Add(new StatementRow(rows.Count + 1, null, null, null, "", "", null, null, null,
                $"Alter Saldo und Buchungen ergeben {balance.ToString("N2", German)} €, laut Auszug ist der neue Saldo "
                + $"{expected.ToString("N2", German)} € – der Auszug wurde nicht vollständig gelesen."));
        }
        return new PdfStatementAccount(iban, result);
    }

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
}
