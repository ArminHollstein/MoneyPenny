using System.Text.Json;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Importing;

/// <summary>Spaltenpositionen (0-basiert) der Zielfelder; <c>null</c> = nicht vorhanden.</summary>
public sealed record CsvColumns
{
    public int? BookingDate { get; init; }
    public int? ValueDate { get; init; }
    public int? Counterparty { get; init; }
    public int? BookingText { get; init; }
    public int? Purpose { get; init; }
    public int? CounterpartyIban { get; init; }
    public int? Amount { get; init; }
    public int? Debit { get; init; }
    public int? Credit { get; init; }
    public int? Balance { get; init; }
    public int? Notes { get; init; }
}

/// <summary>
/// Spaltennamen der Zielfelder, Alternativen durch <c>|</c> getrennt (z. B. "Valuta|Wertstellungsdatum").
/// Gefundene Namen haben Vorrang vor den Positionen in <see cref="CsvColumns"/>.
/// </summary>
public sealed record CsvColumnNames
{
    public string? BookingDate { get; init; }
    public string? ValueDate { get; init; }
    public string? Counterparty { get; init; }
    public string? BookingText { get; init; }
    public string? Purpose { get; init; }
    public string? CounterpartyIban { get; init; }
    public string? Amount { get; init; }
    public string? Debit { get; init; }
    public string? Credit { get; init; }
    public string? Balance { get; init; }
    public string? Notes { get; init; }
}

/// <summary>
/// Wie eine CSV-Datei gelesen wird. Spalten werden bevorzugt über ihren Namen in der Kopfzeile gefunden
/// (<see cref="HeaderNames"/>), sonst über ihre Position (<see cref="Columns"/>). Banken fügen Spalten ein
/// (ING: "Notiz"), benennen sie um ("Valuta" vs. "Wertstellungsdatum") oder doppelt ("Währung").
/// </summary>
public sealed record CsvLayout
{
    public const string AutoEncoding = "auto";

    public string Encoding { get; init; } = AutoEncoding;
    public string Delimiter { get; init; } = ";";

    /// <summary>Text, mit dem die Kopfzeile beginnt; davor stehende Infozeilen werden übersprungen.</summary>
    public string? HeaderMarker { get; init; }

    /// <summary>Feste Zahl zu überspringender Zeilen vor der Kopfzeile, falls kein <see cref="HeaderMarker"/> gesetzt ist.</summary>
    public int SkipLines { get; init; }

    public string DateFormat { get; init; } = "dd.MM.yyyy";
    public string DecimalSeparator { get; init; } = ",";
    public AmountMode AmountMode { get; init; } = AmountMode.SingleSigned;

    /// <summary>Vorzeichen umdrehen (manche Kreditkartenexporte führen Ausgaben positiv).</summary>
    public bool InvertAmount { get; init; }

    /// <summary>Schlüssel einer Infozeile vor der Kopfzeile, die die IBAN enthält (ING: "IBAN").</summary>
    public string? IbanPreambleKey { get; init; }

    public CsvColumns Columns { get; init; } = new();

    /// <summary>Optional: Spaltennamen, die Vorrang vor den Positionen haben.</summary>
    public CsvColumnNames? HeaderNames { get; init; }

    public string ThousandsSeparator => DecimalSeparator == "," ? "." : ",";

    private sealed record MappingJson(string? HeaderMarker, bool InvertAmount, string? IbanPreambleKey, CsvColumns Columns, CsvColumnNames? HeaderNames = null);

    /// <summary>Ermittelt die tatsächlichen Spaltenpositionen anhand der Kopfzeile einer Datei.</summary>
    public CsvColumns ResolveColumns(IReadOnlyList<string> header)
    {
        if (HeaderNames is not { } names)
        {
            return Columns;
        }

        var knownNames = new[]
            {
                names.BookingDate, names.ValueDate, names.Counterparty, names.BookingText, names.Purpose, names.CounterpartyIban,
                names.Amount, names.Debit, names.Credit, names.Balance, names.Notes,
            }
            .SelectMany(Aliases)
            .ToList();

        int? Find(string? aliases, int? fallback)
        {
            if (string.IsNullOrWhiteSpace(aliases))
            {
                return fallback;
            }
            foreach (var alias in Aliases(aliases))
            {
                for (var i = 0; i < header.Count; i++)
                {
                    if (DamagedText.MatchesIgnoringDamage(header[i], alias))
                    {
                        return i;
                    }
                }
            }
            return IsOtherKnownColumn(fallback) ? null : fallback;
        }

        // Fehlt eine Spalte (z. B. "Saldo"), darf ihre Ersatzposition nicht auf eine andere erkannte Spalte zeigen –
        // sonst würde etwa ein Verwendungszweck als Saldo gelesen.
        bool IsOtherKnownColumn(int? index) =>
            index is { } i && i < header.Count && knownNames.Any(name => DamagedText.MatchesIgnoringDamage(header[i], name));

        return new CsvColumns
        {
            BookingDate = Find(names.BookingDate, Columns.BookingDate),
            ValueDate = Find(names.ValueDate, Columns.ValueDate),
            Counterparty = Find(names.Counterparty, Columns.Counterparty),
            BookingText = Find(names.BookingText, Columns.BookingText),
            Purpose = Find(names.Purpose, Columns.Purpose),
            CounterpartyIban = Find(names.CounterpartyIban, Columns.CounterpartyIban),
            Amount = Find(names.Amount, Columns.Amount),
            Debit = Find(names.Debit, Columns.Debit),
            Credit = Find(names.Credit, Columns.Credit),
            Balance = Find(names.Balance, Columns.Balance),
            Notes = Find(names.Notes, Columns.Notes),
        };
    }

    private static IEnumerable<string> Aliases(string? names) =>
        (names ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static CsvLayout FromProfile(ImportProfile profile)
    {
        var mapping = JsonSerializer.Deserialize<MappingJson>(profile.ColumnMapping) ?? new MappingJson(null, false, null, new CsvColumns());
        return new CsvLayout
        {
            Encoding = profile.Encoding,
            Delimiter = profile.Delimiter,
            SkipLines = profile.SkipLines,
            DateFormat = profile.DateFormat,
            DecimalSeparator = profile.DecimalSeparator,
            AmountMode = profile.AmountMode,
            HeaderMarker = mapping.HeaderMarker,
            InvertAmount = mapping.InvertAmount,
            IbanPreambleKey = mapping.IbanPreambleKey,
            Columns = mapping.Columns ?? new CsvColumns(),
            HeaderNames = mapping.HeaderNames,
        };
    }

    public void ApplyTo(ImportProfile profile)
    {
        profile.Encoding = Encoding;
        profile.Delimiter = Delimiter;
        profile.SkipLines = SkipLines;
        profile.DateFormat = DateFormat;
        profile.DecimalSeparator = DecimalSeparator;
        profile.AmountMode = AmountMode;
        profile.ColumnMapping = JsonSerializer.Serialize(new MappingJson(HeaderMarker, InvertAmount, IbanPreambleKey, Columns, HeaderNames));
    }

    /// <summary>
    /// Standardprofil für CSV-Exporte der ING. Spalten werden über ihre Namen gefunden, damit alle bekannten
    /// Varianten passen (mit/ohne Spalte "Notiz", "Valuta" oder "Wertstellungsdatum"); die Positionen sind Rückfall.
    /// </summary>
    public static CsvLayout Ing { get; } = new()
    {
        Encoding = AutoEncoding,
        Delimiter = ";",
        HeaderMarker = "Buchung;",
        DateFormat = "dd.MM.yyyy",
        DecimalSeparator = ",",
        AmountMode = AmountMode.SingleSigned,
        IbanPreambleKey = "IBAN",
        Columns = new CsvColumns
        {
            BookingDate = 0,
            ValueDate = 1,
            Counterparty = 2,
            BookingText = 3,
            Purpose = 4,
            Balance = 5,
            Amount = 7,
        },
        HeaderNames = new CsvColumnNames
        {
            BookingDate = "Buchung|Buchungsdatum",
            ValueDate = "Valuta|Wertstellungsdatum|Wertstellung",
            Counterparty = "Auftraggeber/Empfänger|Auftraggeber / Empfänger",
            BookingText = "Buchungstext",
            Purpose = "Verwendungszweck",
            Balance = "Saldo",
            Amount = "Betrag",
            Notes = "Notiz",
        },
    };
}
