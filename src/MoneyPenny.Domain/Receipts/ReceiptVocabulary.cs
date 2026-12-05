using System.Text.RegularExpressions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Standardwörter, an denen der Parser Zeilen eines Kassenbons erkennt – gelten für jedes Händlerformat. Alle Wörter in
/// Großbuchstaben ohne Umlaute und Satzzeichen (<see cref="Normalize"/>), verglichen als ganze Wörter.
/// </summary>
public static partial class ReceiptVocabulary
{
    /// <summary>Kennzeichnen die zu zahlende Summe; längere Wendungen zuerst.</summary>
    public static IReadOnlyList<string> TotalLabels { get; } = ["ZU ZAHLEN", "GESAMTBETRAG", "ENDSUMME", "SUMME", "GESAMT", "TOTAL"];

    /// <summary>Rabatt unter einem Artikel – wird eine eigene Position, die zur Position darüber zählt.</summary>
    public static IReadOnlyList<string> DiscountLabels { get; } =
        ["RABATT", "PREISVORTEIL", "PREISNACHLASS", "NACHLASS", "COUPON", "AKTION", "ERMAESSIGUNG", "REDUZIERT"];

    public static IReadOnlyList<string> DepositLabels { get; } = ["PFAND", "LEERGUT", "EINWEG", "MEHRWEG", "PFANDRUECKGABE", "PFANDBON"];

    /// <summary>Zeilen ohne Ware: Zwischensumme, Steuer, Zahlart, Kopf und Fuß des Bons.</summary>
    public static IReadOnlyList<string> NoiseLabels { get; } =
    [
        "ZWISCHENSUMME", "ZW SUMME", "MWST", "UST", "STEUER", "NETTO", "BRUTTO", "TEL", "TELEFON", "KARTENZAHLUNG", "KARTE", "KREDITKARTE",
        "BAR", "RUECKGELD", "GEGEBEN", "GIROCARD", "MAESTRO", "VISA", "MASTERCARD", "KASSE", "KASSIERER", "BON", "BELEG",
        "POSTEN", "ANZAHL", "ARTIKEL", "UID", "STEUERNUMMER", "TSE", "TRANSAKTION", "SIGNATUR", "VIELEN DANK", "OEFFNUNGSZEITEN",
    ];

    /// <summary>
    /// Schreibweise, in der der Parser vergleicht: Großbuchstaben ohne Umlaute, Satzzeichen als Leerzeichen
    /// („www.lidl.de“ → „WWW LIDL DE“, „Zu zahlen“ → „ZU ZAHLEN“).
    /// </summary>
    public static string Normalize(string word) =>
        NotAWordCharacter().Replace(AsciiFolding.ToUpperAscii(word), " ").Trim();

    /// <summary>Wörter einer Liste in Vergleichsschreibweise, ohne leere und doppelte.</summary>
    public static List<string> NormalizeAll(IEnumerable<string>? words) =>
        (words ?? []).Select(Normalize).Where(w => w.Length > 0).Distinct().ToList();

    [GeneratedRegex(@"[^A-Z0-9%]+")]
    private static partial Regex NotAWordCharacter();
}
