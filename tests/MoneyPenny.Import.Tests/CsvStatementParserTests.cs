using System.Text;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Import.Csv;

namespace MoneyPenny.Import.Tests;

public class CsvStatementParserTests
{
    private readonly CsvStatementParser _parser = new();

    public static TheoryData<string> IngVariants => ["utf8", "ansi", "ohne-vorspann", "utf16le", "utf16be", "utf16le-ohne-bom"];

    // Die Notiz-Variante hat andere Inhalte und wird in einem eigenen Test geprüft.

    private static byte[] Sample(string variant) => variant switch
    {
        "utf8" => IngSamples.Utf8WithValuta,
        "ansi" => IngSamples.AnsiWithWertstellungsdatum,
        "utf16le" => IngSamples.Utf16(Encoding.Unicode, withBom: true),
        "utf16be" => IngSamples.Utf16(Encoding.BigEndianUnicode, withBom: true),
        "utf16le-ohne-bom" => IngSamples.Utf16(Encoding.Unicode, withBom: false),
        _ => IngSamples.WithoutPreamble,
    };

    [Theory]
    [MemberData(nameof(IngVariants))]
    public void Ing_AllVariantsYieldSameRows(string variant)
    {
        var statement = _parser.Parse(Sample(variant), CsvLayout.Ing);

        Assert.True(statement.HeaderFound);
        Assert.Equal(3, statement.Rows.Count);
        Assert.All(statement.Rows, r => Assert.True(r.IsValid, r.Error));

        var bakery = statement.Rows[0];
        Assert.Equal(new DateOnly(2026, 11, 3), bakery.BookingDate);
        Assert.Equal(-20.00m, bakery.Amount);
        Assert.Equal(1480.00m, bakery.Balance);
        Assert.Equal("Bäckerei Müller", bakery.Counterparty);
        Assert.Equal("Kartenzahlung; Filiale 12", bakery.Purpose);
        Assert.Equal("Lastschrift", bakery.BookingText);
        Assert.Equal(2000m, statement.Rows[2].Amount);
    }

    [Fact]
    public void Ing_VariantWithNotizColumn_IsReadByColumnNames()
    {
        var statement = _parser.Parse(IngSamples.AnsiWithNotiz, CsvLayout.Ing);

        Assert.Equal(3, statement.Rows.Count);
        Assert.All(statement.Rows, r => Assert.True(r.IsValid, r.Error));

        var lidl = statement.Rows[0];
        Assert.Equal((new DateOnly(2025, 1, 16), -20.00m, 1480.00m), (lidl.BookingDate, lidl.Amount, lidl.Balance));
        Assert.Equal("VISA LIDL SAGT DANKE", lidl.Counterparty);
        Assert.StartsWith("NR XXXX 2011 WUPPERTAL", lidl.Purpose);
        Assert.Null(lidl.Notes);
        Assert.Equal(("Sparen", "Sparrate"), (statement.Rows[1].Notes, statement.Rows[1].Purpose));
        Assert.Equal("Übertrag", statement.Rows[1].BookingText);
        Assert.Equal("DE89370400440532013000", statement.Iban);
    }

    [Fact]
    public void Ing_RowWithMissingColumn_IsReadFromRowEnd()
    {
        // Echter ING-Export ohne Saldo-Spalte; einzelne Zeilen haben eine Spalte zu wenig. Inhalte erfunden.
        var csv = Encoding.UTF8.GetBytes(
            """
            Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Notiz;Verwendungszweck;Betrag;Währung
            15.03.2022;15.03.2022;Bäckerei Müller;Lastschrift;;Kartenzahlung;-4,50;EUR
            14.03.2022;14.03.2022;Stadtwerke;;Abschlag März;-86,00;EUR
            13.03.2022;13.03.2022;Sportverein;Lastschrift;;12345;-30,00;EUR
            """);

        var rows = _parser.Parse(csv, CsvLayout.Ing).Rows;

        Assert.All(rows, r => Assert.True(r.IsValid, r.Error));
        // Ohne Saldo-Spalte bleibt der Saldo leer – auch wenn der Verwendungszweck eine Zahl ist.
        Assert.All(rows, r => Assert.Null(r.Balance));
        Assert.Equal("12345", rows[2].Purpose);
        Assert.Equal((-86.00m, "Abschlag März", "Stadtwerke", (decimal?)null), (rows[1].Amount, rows[1].Purpose, rows[1].Counterparty, rows[1].Balance));
        Assert.Equal((-4.50m, "Kartenzahlung"), (rows[0].Amount, rows[0].Purpose));
    }

    [Fact]
    public void Ing_MergedFileWithMixedFormats_ReadsAmountAndBalanceFromRowEnd()
    {
        // Mehrere Exporte unter einer Kopfzeile: mit Notiz, mit Kategorie und Notiz, ohne Saldo.
        var csv = Encoding.UTF8.GetBytes(
            """
            Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
            04.03.2023;04.03.2023;Händler A;Lastschrift;Einkauf;1.000,00;EUR;-10,00;EUR
            03.03.2023;03.03.2023;Händler B;Lastschrift;;Einkauf mit Notiz;1.010,00;EUR;-20,00;EUR
            02.03.2023;02.03.2023;Händler C;Lastschrift;Kategorie;Notiz C;Einkauf mit Kategorie;1.030,00;EUR;-30,00;EUR
            01.03.2023;01.03.2023;Händler D;Lastschrift;;Einkauf ohne Saldo;-40,00;EUR
            """);

        var rows = _parser.Parse(csv, CsvLayout.Ing).Rows;

        Assert.All(rows, r => Assert.True(r.IsValid, r.Error));
        Assert.Equal([-10.00m, -20.00m, -30.00m, -40.00m], rows.Select(r => r.Amount!.Value));
        Assert.Equal([1000.00m, 1010.00m, 1030.00m, null], rows.Select(r => r.Balance));
        Assert.Equal(["Einkauf", "Einkauf mit Notiz", "Einkauf mit Kategorie", "Einkauf ohne Saldo"], rows.Select(r => r.Purpose));
    }

    [Fact]
    public void ResolveColumns_FallsBackToPositionsForUnknownNames()
    {
        var columns = CsvLayout.Ing.ResolveColumns(["Datum", "Valuta", "Wer", "Text", "Zweck", "Stand", "W", "Summe", "W"]);

        Assert.Equal((0, 1, 7), (columns.BookingDate, columns.ValueDate, columns.Amount));
        Assert.Null(columns.Notes);
    }

    [Fact]
    public void FileDamagedByEditor_IsFlagged_AndColumnsAreStillFoundByName()
    {
        // ANSI-Export, in einem Editor als UTF-8 geöffnet und gespeichert: Umlaute werden zu U+FFFD.
        var ansiBytes = IngSamples.AnsiWithNotiz;
        var damaged = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(ansiBytes));

        var statement = _parser.Parse(damaged, CsvLayout.Ing);

        Assert.True(statement.HasDamagedCharacters);
        Assert.Equal("Auftraggeber/Empf�nger", statement.Header[2]);
        Assert.All(statement.Rows, r => Assert.True(r.IsValid, r.Error));
        Assert.Equal([-20m, -500m, 2000m], statement.Rows.Select(r => r.Amount!.Value));
        Assert.Equal("VISA LIDL SAGT DANKE", statement.Rows[0].Counterparty);
    }

    [Fact]
    public void OriginalAnsiFile_IsNotFlagged()
    {
        var statement = _parser.Parse(IngSamples.AnsiWithNotiz, CsvLayout.Ing);

        Assert.False(statement.HasDamagedCharacters);
        Assert.Equal("Auftraggeber/Empfänger", statement.Header[2]);
    }

    [Fact]
    public void Ing_DetectsEncoding()
    {
        Assert.Equal("utf-8", _parser.Parse(IngSamples.Utf8WithValuta, CsvLayout.Ing).EncodingName);
        Assert.Equal("windows-1252", _parser.Parse(IngSamples.AnsiWithWertstellungsdatum, CsvLayout.Ing).EncodingName);
    }

    [Fact]
    public void Ing_ReadsIbanFromPreamble()
    {
        Assert.Equal("DE89370400440532013000", _parser.Parse(IngSamples.Utf8WithValuta, CsvLayout.Ing).Iban);
        Assert.Null(_parser.Parse(IngSamples.WithoutPreamble, CsvLayout.Ing).Iban);
    }

    [Fact]
    public void MissingHeader_ReturnsEmptyStatement()
    {
        var statement = _parser.Parse(Encoding.UTF8.GetBytes("a;b;c\n1;2;3"), CsvLayout.Ing);

        Assert.False(statement.HeaderFound);
        Assert.Empty(statement.Rows);
    }

    [Fact]
    public void InvalidValues_AreReportedPerRow()
    {
        var csv = "Buchung;Valuta;A;B;C;Saldo;W;Betrag;W\n32.13.2026;;X;;;1,00;EUR;abc;EUR\n01.11.2026;;Y;;;1,00;EUR;-5,00;EUR";

        var rows = _parser.Parse(Encoding.UTF8.GetBytes(csv), CsvLayout.Ing).Rows;

        Assert.Contains("Buchungsdatum", rows[0].Error);
        Assert.Contains("Betrag", rows[0].Error);
        Assert.True(rows[1].IsValid);
    }

    [Fact]
    public void CustomLayout_DebitCreditWithSkipLinesAndInvert()
    {
        var csv = "Export\nDatum,Text,Soll,Haben\n2026-11-01,Gehalt,,\"2,000.00\"\n2026-11-02,Miete,950.00,";
        var layout = new CsvLayout
        {
            Encoding = "utf-8",
            Delimiter = ",",
            SkipLines = 1,
            DateFormat = "yyyy-MM-dd",
            DecimalSeparator = ".",
            AmountMode = AmountMode.DebitCredit,
            Columns = new CsvColumns { BookingDate = 0, Purpose = 1, Debit = 2, Credit = 3 },
        };

        var rows = _parser.Parse(Encoding.UTF8.GetBytes(csv), layout).Rows;

        Assert.Equal([2000m, -950m], rows.Select(r => r.Amount!.Value));
        Assert.Equal([-2000m, 950m], _parser.Parse(Encoding.UTF8.GetBytes(csv), layout with { InvertAmount = true }).Rows.Select(r => r.Amount!.Value));
    }

    [Fact]
    public void ReadRaw_ReturnsHeaderAndSamples()
    {
        var raw = _parser.ReadRaw(IngSamples.Utf8WithValuta, CsvLayout.Ing, sampleRows: 2);

        Assert.Equal("Valuta", raw.Header[1]);
        Assert.Equal(2, raw.SampleRows.Count);
    }

    [Fact]
    public void LayoutRoundTripsThroughProfile()
    {
        var profile = new ImportProfile();
        CsvLayout.Ing.ApplyTo(profile);

        Assert.Equal(CsvLayout.Ing, CsvLayout.FromProfile(profile));
    }
}
