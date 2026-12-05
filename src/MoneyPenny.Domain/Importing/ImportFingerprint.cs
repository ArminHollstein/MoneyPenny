using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MoneyPenny.Domain.Importing;

/// <summary>Die Merkmale einer Kontobewegung, aus denen ihr Fingerabdruck gebildet wird.</summary>
public readonly record struct FingerprintSource(DateOnly BookingDate, decimal Amount, string Counterparty, string Purpose);

/// <summary>
/// Fingerabdruck einer importierten Buchung zur Dublettenerkennung. Kontoauszüge haben keine eindeutige ID;
/// deshalb zählt ein laufender Index identische Buchungen innerhalb einer Datei mit
/// (zwei gleiche Bäckereibesuche am selben Tag bleiben so zwei Buchungen).
/// </summary>
/// <remarks>
/// Umlaute und das Ersatzzeichen U+FFFD werden gleich behandelt: Eine im Editor beschädigte Datei
/// ("M�ller"), ihre reparierte Fassung und die Originaldatei ("Müller") ergeben denselben Fingerabdruck.
/// <see cref="ComputeAllLegacy"/> liefert die frühere Variante ohne diese Gleichbehandlung, damit
/// vorher importierte Buchungen weiterhin als Dubletten erkannt werden.
/// </remarks>
public static class ImportFingerprint
{
    private const string UmlautLike = "ÄÖÜäöüß�";

    public static IReadOnlyList<string> ComputeAll(int accountId, IEnumerable<FingerprintSource> rows) =>
        Compute(accountId, rows, foldUmlauts: true);

    public static IReadOnlyList<string> ComputeAllLegacy(int accountId, IEnumerable<FingerprintSource> rows) =>
        Compute(accountId, rows, foldUmlauts: false);

    /// <summary>Großschreibung, einfacher Leerraum, Umlaute und Ersatzzeichen als "?".</summary>
    public static string NormalizeText(string? text) => Normalize(text, foldUmlauts: true);

    private static IReadOnlyList<string> Compute(int accountId, IEnumerable<FingerprintSource> rows, bool foldUmlauts)
    {
        var occurrences = new Dictionary<string, int>();
        var result = new List<string>();
        foreach (var row in rows)
        {
            var key = string.Join('|', accountId, row.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.Amount.ToString("0.00", CultureInfo.InvariantCulture),
                Normalize(row.Counterparty, foldUmlauts), Normalize(row.Purpose, foldUmlauts));
            var occurrence = occurrences.GetValueOrDefault(key);
            occurrences[key] = occurrence + 1;
            result.Add(Hash($"{key}|{occurrence}"));
        }
        return result;
    }

    private static string Normalize(string? text, bool foldUmlauts)
    {
        var collapsed = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        return foldUmlauts
            ? new string(collapsed.Select(c => UmlautLike.Contains(c) ? '?' : c).ToArray())
            : collapsed;
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..32];
}
