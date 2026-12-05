using System.Text;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Categorization;

/// <summary>
/// Bereinigte Gegenseite als Vergleichsschlüssel für den Kategorie-Vorschlag: Großschreibung, Umlaute ausgeschrieben,
/// ohne Sonderzeichen, Rechtsformen, Filial- und Belegnummern und Zusätze wie „SAGT DANKE“. Ein Ort am Ende bleibt stehen –
/// er ist nicht sicher von einem Namensteil zu unterscheiden. Ein leerer Schlüssel bedeutet: keine Aussage.
/// </summary>
public static class CounterpartyKey
{
    private static readonly string[] LegalForms =
    [
        "GMBH CO KGAA", "GMBH CO KG", "GMBH CO OHG", "AG CO KG", "SE CO KG", "UG CO KG", "CO KG",
        "GMBH", "MBH", "AG", "KGAA", "KG", "OHG", "SE", "UG", "HAFTUNGSBESCHRAENKT", "GBR",
        "E K", "E KFM", "E KFR", "E V", "LTD", "INC", "S A R L", "SARL", "S C A", "SCA", "B V", "BV", "N V",
    ];

    private static readonly string[] Additions = ["SAGT DANKE", "VIELEN DANK", "DANKT"];

    private static readonly string[] BranchMarkers = ["FILIALE", "FIL", "NR"];

    /// <summary>Längste Wortfolge zuerst, damit „GMBH CO KG“ vor „GMBH“ greift.</summary>
    private static readonly string[][] NoisePhrases = LegalForms.Concat(Additions).Concat(BranchMarkers)
        .Select(p => p.Split(' '))
        .OrderByDescending(p => p.Length)
        .ToArray();

    /// <summary>Ab so vielen Ziffern gilt ein Wort als Filial-, Terminal- oder Belegnummer.</summary>
    private const int NumberNoiseDigits = 3;

    /// <summary>Kartenzahlungen beginnen mit VISA; die Zahlart gehört nicht zum Händler (<c>VISA MUSTERSHOP</c> = <c>MUSTERSHOP</c>).</summary>
    private const string CardPrefix = "VISA";

    public static string Normalize(string? counterparty)
    {
        if (string.IsNullOrWhiteSpace(counterparty))
        {
            return "";
        }

        var words = Words(AsciiFolding.ToUpperAscii(counterparty)).Where(w => !IsNumberNoise(w)).ToList();
        if (words.Count > 0 && words[0] == CardPrefix)
        {
            words.RemoveAt(0);
        }
        return string.Join(' ', WithoutNoisePhrases(words));
    }

    /// <summary>
    /// Gleiche Gegenseite oder Teil davon: Alle Wörter des kürzeren Schlüssels kommen im längeren vor
    /// (<c>Lidl</c> = <c>LIDL SAGT DANKE 1234 BERLIN</c>). Ohne Schlüssel auf einer Seite keine Aussage, also <c>false</c>.
    /// </summary>
    public static bool Matches(string? a, string? b)
    {
        var left = Normalize(a).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var right = Normalize(b).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (left.Length == 0 || right.Length == 0)
        {
            return false;
        }
        var (shorter, longer) = left.Length <= right.Length ? (left, right) : (right, left);
        return shorter.All(longer.Contains);
    }

    private static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(c);
            }
            else if (word.Length > 0)
            {
                yield return word.ToString();
                word.Clear();
            }
        }
        if (word.Length > 0)
        {
            yield return word.ToString();
        }
    }

    private static bool IsNumberNoise(string word) =>
        word.All(char.IsDigit) || word.Count(char.IsDigit) >= NumberNoiseDigits;

    private static IEnumerable<string> WithoutNoisePhrases(List<string> words)
    {
        var index = 0;
        while (index < words.Count)
        {
            var noiseLength = NoisePhraseLengthAt(words, index);
            if (noiseLength > 0)
            {
                index += noiseLength;
                continue;
            }
            yield return words[index++];
        }
    }

    private static int NoisePhraseLengthAt(List<string> words, int start) =>
        NoisePhrases.FirstOrDefault(phrase => StartsWith(words, start, phrase))?.Length ?? 0;

    private static bool StartsWith(List<string> words, int start, string[] phrase) =>
        start + phrase.Length <= words.Count
        && phrase.Select((word, offset) => words[start + offset] == word).All(equal => equal);
}
