using System.Text;

namespace MoneyPenny.Import.Tests;

/// <summary>Synthetische ING-Exporte in beiden bekannten Varianten (Kopfzeilen vom Nutzer, Inhalte erfunden).</summary>
internal static class IngSamples
{
    static IngSamples() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const string Preamble =
        """
        Umsatzanzeige;Datei erstellt am: 16.11.2026 18:00
        ;Letztes Update: aktuell

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto
        Bank;ING
        Kunde;Max Mustermann
        Zeitraum;01.11.2026 - 16.11.2026
        Saldo;1.480,00;EUR

        Sortierung;Datum absteigend

        In der CSV-Datei finden Sie alle bereits gebuchten Umsätze.

        """;

    private const string Rows =
        """
        03.11.2026;03.11.2026;Bäckerei Müller;Lastschrift;"Kartenzahlung; Filiale 12";1.480,00;EUR;-20,00;EUR
        03.11.2026;03.11.2026;Max Mustermann;Übertrag;Sparrate;1.500,00;EUR;-500,00;EUR
        01.11.2026;01.11.2026;Musterfirma GmbH;Gehalt/Rente;Gehalt 11/2026;2.000,00;EUR;2.000,00;EUR
        """;

    public static byte[] Utf8WithValuta =>
        Encoding.UTF8.GetBytes(Preamble + "Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung\n" + Rows);

    public static byte[] AnsiWithWertstellungsdatum =>
        Encoding.GetEncoding(1252).GetBytes(
            Preamble + "Buchung;Wertstellungsdatum;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung\n" + Rows);

    /// <summary>Echte Variante (Januar 2025): zusätzliche Spalte "Notiz", ANSI-kodiert. Inhalte anonymisiert.</summary>
    public static byte[] AnsiWithNotiz => Encoding.GetEncoding(1252).GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 19.01.2025 13:13

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto
        Bank;ING
        Kunde;Max Mustermann
        Zeitraum;19.01.2024 - 19.01.2025
        Saldo;1.480,00;EUR

        Sortierung;Datum absteigend

        In der CSV-Datei finden Sie alle bereits gebuchten Umsätze. Die vorgemerkten Umsätze werden nicht aufgenommen, auch wenn sie in Ihrem Internetbanking angezeigt werden.

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Notiz;Verwendungszweck;Saldo;Währung;Betrag;Währung
        16.01.2025;16.01.2025;VISA LIDL SAGT DANKE;Lastschrift;;NR XXXX 2011 WUPPERTAL DE KAUFUMSATZ 14.01 12.97 Google Pay;1.480,00;EUR;-20,00;EUR
        15.01.2025;15.01.2025;Max Mustermann;Übertrag;Sparen;Sparrate;1.500,00;EUR;-500,00;EUR
        14.01.2025;14.01.2025;Musterfirma GmbH;Gehalt/Rente;;Gehalt 01/2025;2.000,00;EUR;2.000,00;EUR
        """);

    /// <summary>Wie mit Excel als „Unicode-Text“ gespeichert: UTF-16, ohne Vorspann.</summary>
    public static byte[] Utf16(Encoding encoding, bool withBom) =>
        [.. withBom ? encoding.Preamble : [], .. encoding.GetBytes(Encoding.UTF8.GetString(WithoutPreamble))];

    public static byte[] WithoutPreamble =>
        Encoding.UTF8.GetBytes("Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung\n" + Rows);
}
