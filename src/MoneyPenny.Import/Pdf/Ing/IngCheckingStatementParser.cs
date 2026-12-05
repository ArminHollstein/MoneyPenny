using System.Text;
using System.Text.RegularExpressions;
using MoneyPenny.Application.Importing;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>
/// Monatlicher Kontoauszug für Giro- und Extra-Konto. Kopf: Alter/Neuer Saldo und IBAN. Je Buchung:
/// Zeile 1 "Buchungsdatum Buchungsart Empfänger … Betrag", Zeile 2 "Valuta Verwendungszweck", danach
/// Fortsetzungszeilen (darunter "Mandat:" und "Referenz:"). Die Tabelle endet mit "Neuer Saldo";
/// Zinsabschluss und Rechtstexte dahinter werden ignoriert.
/// </summary>
internal static partial class IngCheckingStatementParser
{
    public static bool CanParse(IReadOnlyList<StatementLine> lines) => lines.Any(IsTableHeader);

    public static PdfStatement Parse(IReadOnlyList<IReadOnlyList<StatementLine>> pages)
    {
        var all = pages.SelectMany(p => p).ToList();
        var rows = new List<StatementRow>();
        Booking? current = null;
        decimal? closing = null;

        foreach (var page in pages)
        {
            var inTable = false;
            foreach (var line in page)
            {
                if (IsTableHeader(line))
                {
                    inTable = true;
                    continue;
                }
                if (!inTable || line.Text == "Valuta")
                {
                    continue;
                }
                if (line.StartsWith("ING-DiBa"))
                {
                    // Fußzeile mit den Bankangaben
                    inTable = false;
                    continue;
                }
                if (line.StartsWith("Neuer Saldo"))
                {
                    Add(rows, current);
                    closing = line.AmountValue;
                    return Result(all, rows, closing);
                }

                if (line is { LeadingDate: { } date, AmountValue: { } amount })
                {
                    Add(rows, current);
                    current = new Booking(rows.Count + 1, date, amount, line.TextAfterDate);
                }
                else if (line.Amount is not null)
                {
                    Add(rows, current);
                    current = null;
                    rows.Add(Invalid(rows.Count + 1, $"Zeile „{line.Text} {line.Amount}“ ist keine Buchung."));
                }
                else
                {
                    current?.Append(line);
                }
            }
        }
        Add(rows, current);
        return Result(all, rows, closing);
    }

    private static PdfStatement Result(IReadOnlyList<StatementLine> lines, IReadOnlyList<StatementRow> rows, decimal? closing)
    {
        var opening = HeaderBalance(lines, OpeningPattern());
        closing ??= HeaderBalance(lines, ClosingPattern());
        var iban = lines.Select(l => l.Iban()).FirstOrDefault(i => i is not null);
        return new PdfStatement([StatementAccountBuilder.Build(iban, opening, closing, rows)]);
    }

    /// <summary>Saldo aus dem Kopf rechts oben ("Alter Saldo 7.751,14 Euro").</summary>
    private static decimal? HeaderBalance(IEnumerable<StatementLine> lines, Regex pattern) =>
        lines.Select(l => pattern.Match(l.Text)).FirstOrDefault(m => m.Success) is { } m ? GermanNumber.Parse(m.Groups[1].Value) : null;

    /// <summary>"Buchung Buchung / Verwendungszweck Betrag (EUR)".</summary>
    private static bool IsTableHeader(StatementLine line) =>
        line.StartsWith("Buchung") && line.Text.Contains("Verwendungszweck", StringComparison.OrdinalIgnoreCase);

    private static void Add(List<StatementRow> rows, Booking? booking)
    {
        if (booking is not null)
        {
            rows.Add(booking.ToRow());
        }
    }

    private static StatementRow Invalid(int number, string error) =>
        new(number, null, null, null, "", "", null, null, null, error);

    [GeneratedRegex(@"\bAlter Saldo\s+(-?[\d.]+,\d{2})")]
    private static partial Regex OpeningPattern();

    [GeneratedRegex(@"\bNeuer Saldo\s+(-?[\d.]+,\d{2})")]
    private static partial Regex ClosingPattern();

    private sealed class Booking(int number, DateOnly bookingDate, decimal amount, string firstLine)
    {
        private readonly StringBuilder _purpose = new();
        private readonly List<string> _notes = [];
        private DateOnly? _valueDate;
        private bool _expectsValueDate = true;

        /// <summary>Zeile 2 beginnt mit der Valuta; alle weiteren Zeilen setzen den Verwendungszweck fort.</summary>
        public void Append(StatementLine line)
        {
            var text = line.Text;
            if (_expectsValueDate && line.LeadingDate is { } valueDate)
            {
                _valueDate = valueDate;
                text = line.TextAfterDate;
            }
            _expectsValueDate = false;

            if (line.StartsWith("Mandat") || line.StartsWith("Referenz"))
            {
                _notes.Add(text);
            }
            else if (text.Length > 0)
            {
                _purpose.Append(_purpose.Length == 0 ? "" : " ").Append(text);
            }
        }

        /// <summary>Zeile 1: erstes Wort ist die Buchungsart (Lastschrift, Gutschrift …), der Rest der Empfänger.</summary>
        public StatementRow ToRow()
        {
            var parts = firstLine.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var bookingText = parts.Length > 0 ? parts[0] : null;
            var counterparty = parts.Length > 1 ? parts[1] : "";
            return new StatementRow(number, bookingDate, _valueDate, amount, counterparty, _purpose.ToString(), bookingText, null, null,
                null, _notes.Count == 0 ? null : string.Join(Environment.NewLine, _notes));
        }
    }
}
