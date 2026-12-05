using MoneyPenny.Application.Importing;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>
/// Sparkonten-Kontoauszug (z. B. VL-Sparen), Tabelle "Valuta Vorgang Euro". Je Konto ein Abschnitt:
/// Kontoname, "IBAN … / Kontonummer …", "alter Saldo", Buchungen "Datum Vorgang Betrag", "neuer Saldo".
/// Ohne Empfänger und Verwendungszweck – der Vorgang wird zum Buchungstext.
/// </summary>
internal static class IngSavingsStatementParser
{
    public static bool CanParse(IReadOnlyList<StatementLine> lines) =>
        lines.Any(l => l.StartsWith("Valuta") && l.Text.Contains("Vorgang", StringComparison.OrdinalIgnoreCase));

    public static PdfStatement Parse(IReadOnlyList<StatementLine> lines)
    {
        var accounts = new List<PdfStatementAccount>();
        Section? section = null;
        foreach (var line in lines)
        {
            if (line.Iban() is { } iban)
            {
                section = new Section(iban);
            }
            else if (section is null)
            {
                continue;
            }
            else if (line.StartsWith("alter Saldo"))
            {
                section.Opening = line.AmountValue;
            }
            else if (line.StartsWith("neuer Saldo"))
            {
                accounts.Add(StatementAccountBuilder.Build(section.Iban, section.Opening, line.AmountValue, section.Rows));
                section = null;
            }
            else if (line is { LeadingDate: { } date, AmountValue: { } amount })
            {
                section.Rows.Add(new StatementRow(section.Rows.Count + 1, date, date, amount, "", "", line.TextAfterDate, null, null, null));
            }
        }
        if (section is not null)
        {
            accounts.Add(StatementAccountBuilder.Build(section.Iban, section.Opening, null, section.Rows));
        }
        return new PdfStatement(accounts);
    }

    private sealed class Section(string iban)
    {
        public string Iban { get; } = iban;
        public decimal? Opening { get; set; }
        public List<StatementRow> Rows { get; } = [];
    }
}
