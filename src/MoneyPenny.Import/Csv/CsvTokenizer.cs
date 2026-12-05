using System.Text;

namespace MoneyPenny.Import.Csv;

/// <summary>Ein Datensatz mit der Zeilennummer, in der er beginnt (1-basiert).</summary>
internal sealed record CsvRecord(int LineNumber, IReadOnlyList<string> Cells);

/// <summary>
/// Zerlegt CSV-Text nach RFC 4180: Felder in Anführungszeichen dürfen Trennzeichen, Zeilenumbrüche
/// und verdoppelte Anführungszeichen ("") enthalten. Leerzeilen werden übersprungen, Felder getrimmt.
/// </summary>
internal static class CsvTokenizer
{
    public static IReadOnlyList<CsvRecord> Tokenize(string text, string delimiter)
    {
        var records = new List<CsvRecord>();
        var cells = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var recordStart = 1;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    if (c == '\n') line++;
                    field.Append(c);
                }
            }
            else if (c == '"' && field.ToString().Trim().Length == 0)
            {
                field.Clear();
                inQuotes = true;
            }
            else if (string.CompareOrdinal(text, i, delimiter, 0, delimiter.Length) == 0)
            {
                cells.Add(field.ToString().Trim());
                field.Clear();
                i += delimiter.Length - 1;
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndRecord();
                line++;
                recordStart = line;
            }
            else
            {
                field.Append(c);
            }
        }
        EndRecord();
        return records;

        void EndRecord()
        {
            cells.Add(field.ToString().Trim());
            field.Clear();
            if (cells.Any(cell => cell.Length > 0))
            {
                records.Add(new CsvRecord(recordStart, cells.ToList()));
            }
            cells.Clear();
        }
    }
}
