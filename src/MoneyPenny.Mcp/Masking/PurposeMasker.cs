using System.Text.RegularExpressions;

namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Maskiert den Verwendungszweck einer Buchung in dieser Reihenfolge: IBANs, E-Mail-Adressen, Telefonnummern, der Name
/// einer pseudonymisierten Gegenseite, zuletzt lange Ziffernfolgen (Kunden-, Vertrags- und Mandatsnummern).
/// Die Reihenfolge zählt: Eine IBAN besteht aus Vierergruppen, die die Ziffernregel nicht mehr träfe.
/// </summary>
internal static partial class PurposeMasker
{
    private const int MinNamePartLength = 3;
    private const int MinPhoneDigits = 8;

    /// <summary>Namensbestandteile, die in normalen Sätzen vorkommen und kein Hinweis auf die Person sind.</summary>
    private static readonly HashSet<string> NameParticles = new(StringComparer.OrdinalIgnoreCase)
    {
        "von", "van", "der", "den", "dem", "des", "zur", "zum", "und", "the", "and",
    };

    /// <param name="text">Verwendungszweck.</param>
    /// <param name="personName">Name der Gegenseite, wenn sie pseudonymisiert wird; sonst <c>null</c> (Firma).</param>
    /// <param name="pseudonym">Pseudonym, das an die Stelle des Namens tritt.</param>
    public static string Mask(string text, string? personName = null, string? pseudonym = null)
    {
        var result = IbanMasker.MaskAllIn(text);
        result = EmailPattern().Replace(result, "[E-Mail]");
        result = PhoneCandidate().Replace(result, m => IsPhoneNumber(m.Value) ? "[Telefon]" : m.Value);
        if (!string.IsNullOrWhiteSpace(personName) && pseudonym is not null)
        {
            result = ReplaceName(result, personName, pseudonym);
        }
        return DigitRun().Replace(result, m => new string('*', m.Length));
    }

    /// <summary>
    /// Erst der ganze Name (in beliebiger Schreibweise der Trennzeichen), dann jeder Namensbestandteil einzeln – auch
    /// „Mustermann Max“ oder „M. Mustermann“ sollen den Namen nicht verraten. Zu viel zu ersetzen ist hier die sichere Seite.
    /// </summary>
    private static string ReplaceName(string text, string name, string pseudonym)
    {
        var parts = NameParts(name);
        if (parts.Count == 0)
        {
            return text;
        }

        var whole = $@"(?<!\p{{L}}){string.Join(@"[\s,]+", parts.Select(Regex.Escape))}(?!\p{{L}})";
        text = Regex.Replace(text, whole, pseudonym, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        var single = parts.Where(IsMeaningfulNamePart).OrderByDescending(p => p.Length).Select(Regex.Escape).ToList();
        if (single.Count == 0)
        {
            return text;
        }
        return Regex.Replace(text, $@"(?<!\p{{L}})(?:{string.Join('|', single)})(?!\p{{L}})", pseudonym,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static List<string> NameParts(string name) =>
        NamePart().Matches(name).Select(m => m.Value).ToList();

    private static bool IsMeaningfulNamePart(string part) =>
        part.Length >= MinNamePartLength && !NameParticles.Contains(part);

    /// <summary>Beginnt mit + oder 0 (Vorwahl) und hat genug Ziffern: schließt Datumsangaben („2026-11-23“) aus.</summary>
    private static bool IsPhoneNumber(string candidate) =>
        candidate.TrimStart('(') is [('+' or '0'), ..] && candidate.Count(char.IsDigit) >= MinPhoneDigits;

    [GeneratedRegex(@"[\w.+\-]+@[\w\-]+(?:\.[\w\-]+)+")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?<![\w.])\(?\+?\d[\d ()/\-]{6,}\d(?!\w)")]
    private static partial Regex PhoneCandidate();

    // Bestandteile mit Bindestrich einzeln („Müller-Beispiel“): Beide Namen sollen verschwinden.
    [GeneratedRegex(@"\p{L}[\p{L}']*")]
    private static partial Regex NamePart();

    // Ab fünf Ziffern am Stück: Kunden-, Vertrags- und Mandatsnummern; Jahreszahlen und kurze Nummern bleiben lesbar.
    [GeneratedRegex(@"\d{5,}")]
    private static partial Regex DigitRun();
}
