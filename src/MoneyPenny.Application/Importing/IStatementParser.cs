namespace MoneyPenny.Application.Importing;

/// <summary>Eine Kontobewegung aus der Datei; bei Lesefehlern ist <see cref="Error"/> gesetzt.</summary>
public sealed record StatementRow(
    int LineNumber,
    DateOnly? BookingDate,
    DateOnly? ValueDate,
    decimal? Amount,
    string Counterparty,
    string Purpose,
    string? BookingText,
    string? CounterpartyIban,
    decimal? Balance,
    string? Error,
    string? Notes = null)
{
    public bool IsValid => Error is null;
}

/// <summary>Ergebnis des Einlesens: Infozeilen vor der Kopfzeile, Kopfzeile und Bewegungen.</summary>
public sealed record ParsedStatement(
    string EncodingName,
    IReadOnlyDictionary<string, string> Preamble,
    IReadOnlyList<string> Header,
    IReadOnlyList<StatementRow> Rows,
    string? Iban,
    bool HasDamagedCharacters = false)
{
    public bool HeaderFound => Header.Count > 0;
}

public static class DamagedText
{
    /// <summary>
    /// Ersatzzeichen U+FFFD: steht in der Datei, wenn sie mit falschem Zeichensatz geöffnet und neu gespeichert
    /// wurde (z. B. ANSI-Export in einem Editor als UTF-8). Die ursprünglichen Umlaute sind dann verloren.
    /// </summary>
    public const char Replacement = '�';

    /// <summary>Vergleicht ohne Groß-/Kleinschreibung; ein Ersatzzeichen im Text passt auf jedes Zeichen.</summary>
    public static bool MatchesIgnoringDamage(string text, string expected)
    {
        var a = text.Trim();
        var b = expected.Trim();
        if (a.Length != b.Length)
        {
            return false;
        }
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] != Replacement && char.ToUpperInvariant(a[i]) != char.ToUpperInvariant(b[i]))
            {
                return false;
            }
        }
        return true;
    }
}

/// <summary>Rohdaten einer Datei für die Spaltenzuordnung im Profil-Editor.</summary>
public sealed record RawStatementPreview(string EncodingName, IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> SampleRows);

public interface IStatementParser
{
    ParsedStatement Parse(byte[] content, CsvLayout layout);

    RawStatementPreview ReadRaw(byte[] content, CsvLayout layout, int sampleRows = 5);
}
