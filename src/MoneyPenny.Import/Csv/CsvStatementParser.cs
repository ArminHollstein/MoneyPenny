using System.Globalization;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Import.Csv;

public sealed class CsvStatementParser : IStatementParser
{
    public ParsedStatement Parse(byte[] content, CsvLayout layout)
    {
        var (lines, encoding) = ReadLines(content, layout);
        var damaged = lines.Any(l => l.Cells.Any(c => c.Contains(DamagedText.Replacement)));
        var section = LocateHeader(lines, layout);
        if (section is null)
        {
            return new ParsedStatement(encoding, new Dictionary<string, string>(), [], [], null, damaged);
        }

        var (preamble, header, records) = section.Value;
        var columns = layout.ResolveColumns(header);
        var rows = records.Select(r => ParseRow(r.LineNumber, r.Cells, AlignToRowEnd(columns, header.Count, r.Cells, layout), layout)).ToList();
        var iban = layout.IbanPreambleKey is { } key && preamble.TryGetValue(key, out var value)
            ? value.Replace(" ", "").ToUpperInvariant()
            : null;
        return new ParsedStatement(encoding, preamble, header, rows, string.IsNullOrEmpty(iban) ? null : iban, damaged);
    }

    public RawStatementPreview ReadRaw(byte[] content, CsvLayout layout, int sampleRows = 5)
    {
        var (lines, encoding) = ReadLines(content, layout);
        var section = LocateHeader(lines, layout);
        return section is { } s
            ? new RawStatementPreview(encoding, s.Header, s.Records.Take(sampleRows).Select(r => r.Cells).ToList())
            : new RawStatementPreview(encoding, [], []);
    }

    private static (IReadOnlyList<CsvRecord> Lines, string Encoding) ReadLines(byte[] content, CsvLayout layout)
    {
        var (text, encoding) = TextDecoder.Decode(content, layout.Encoding);
        return (CsvTokenizer.Tokenize(text, layout.Delimiter), encoding);
    }

    private static (Dictionary<string, string> Preamble, IReadOnlyList<string> Header, IReadOnlyList<CsvRecord> Records)? LocateHeader(
        IReadOnlyList<CsvRecord> lines, CsvLayout layout)
    {
        int headerIndex;
        if (!string.IsNullOrEmpty(layout.HeaderMarker))
        {
            var markerCells = layout.HeaderMarker.Split(layout.Delimiter, StringSplitOptions.RemoveEmptyEntries);
            headerIndex = lines.ToList().FindIndex(l => StartsWith(l.Cells, markerCells));
        }
        else
        {
            headerIndex = layout.SkipLines < lines.Count ? layout.SkipLines : -1;
        }
        if (headerIndex < 0)
        {
            return null;
        }

        var preamble = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Take(headerIndex).Where(l => l.Cells.Count >= 2 && l.Cells[0].Length > 0))
        {
            preamble.TryAdd(line.Cells[0].TrimEnd(':'), line.Cells[1]);
        }

        return (preamble, lines[headerIndex].Cells, lines.Skip(headerIndex + 1).ToList());
    }

    private static bool StartsWith(IReadOnlyList<string> cells, string[] marker) =>
        cells.Count >= marker.Length
        && marker.Select((m, i) => DamagedText.MatchesIgnoringDamage(cells[i], m)).All(x => x);

    /// <summary>
    /// Zeilen mit anderer Spaltenzahl als die Kopfzeile – eine fehlende Spalte im Bankexport oder aus mehreren
    /// Exportformaten zusammengesetzte Dateien: Steht der Betrag laut Kopfzeile am Zeilenende ("Betrag;Währung",
    /// davor ggf. "Saldo;Währung"), werden Betrag, Saldo und Verwendungszweck vom Zeilenende her gelesen.
    /// Datum, Empfänger und Buchungstext bleiben vorn. Passende Zeilen und andere Layouts bleiben unverändert.
    /// </summary>
    private static CsvColumns AlignToRowEnd(CsvColumns columns, int headerCount, IReadOnlyList<string> cells, CsvLayout layout)
    {
        var count = cells.Count;
        if (count == headerCount || layout.AmountMode != AmountMode.SingleSigned || columns.Amount != headerCount - 2
            || count < 4 || !IsCurrency(cells[count - 1]) || ParseDecimal(cells[count - 2], layout) is null)
        {
            return columns;
        }

        var hasBalance = count >= 6 && IsCurrency(cells[count - 3]) && ParseDecimal(cells[count - 4], layout) is not null;
        var purpose = hasBalance ? count - 5 : count - 3;
        var notes = purpose - 1;
        return columns with
        {
            Amount = count - 2,
            Balance = hasBalance && columns.Balance is not null ? count - 4 : null,
            Purpose = columns.Purpose is null ? null : purpose,
            Notes = columns.Notes is not null && notes > (columns.BookingText ?? columns.Counterparty ?? -1) ? notes : null,
        };
    }

    private static bool IsCurrency(string cell) => cell.Trim() is { Length: 3 } code && code.All(char.IsAsciiLetterUpper);

    private static StatementRow ParseRow(int lineNumber, IReadOnlyList<string> cells, CsvColumns columns, CsvLayout layout)
    {
        string? Cell(int? index) => index is { } i && i < cells.Count ? cells[i] : null;

        var errors = new List<string>();
        var bookingDate = ParseDate(Cell(columns.BookingDate), layout.DateFormat);
        if (bookingDate is null)
        {
            errors.Add($"Buchungsdatum „{Cell(columns.BookingDate)}“ passt nicht zum Format {layout.DateFormat}");
        }

        var amount = ReadAmount(Cell, columns, layout);
        if (amount is null)
        {
            errors.Add("Betrag fehlt oder ist ungültig");
        }

        return new StatementRow(
            lineNumber,
            bookingDate,
            ParseDate(Cell(columns.ValueDate), layout.DateFormat),
            amount,
            Cell(columns.Counterparty) ?? "",
            Cell(columns.Purpose) ?? "",
            NullIfEmpty(Cell(columns.BookingText)),
            NullIfEmpty(Cell(columns.CounterpartyIban)),
            ParseDecimal(Cell(columns.Balance), layout),
            errors.Count == 0 ? null : string.Join("; ", errors),
            NullIfEmpty(Cell(columns.Notes)));
    }

    private static decimal? ReadAmount(Func<int?, string?> cell, CsvColumns columns, CsvLayout layout)
    {
        decimal? amount;
        if (layout.AmountMode == AmountMode.DebitCredit)
        {
            var debit = ParseDecimal(cell(columns.Debit), layout);
            var credit = ParseDecimal(cell(columns.Credit), layout);
            amount = debit is null && credit is null ? null : (credit ?? 0) - Math.Abs(debit ?? 0);
        }
        else
        {
            amount = ParseDecimal(cell(columns.Amount), layout);
        }
        return layout.InvertAmount ? -amount : amount;
    }

    private static DateOnly? ParseDate(string? text, string format) =>
        DateOnly.TryParseExact(text?.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static decimal? ParseDecimal(string? text, CsvLayout layout)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var cleaned = text.Replace("€", "").Replace("EUR", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "").Replace(" ", "");
        var format = new NumberFormatInfo
        {
            NumberDecimalSeparator = layout.DecimalSeparator,
            NumberGroupSeparator = layout.ThousandsSeparator,
        };
        return decimal.TryParse(cleaned, NumberStyles.Number, format, out var value) ? value : null;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
