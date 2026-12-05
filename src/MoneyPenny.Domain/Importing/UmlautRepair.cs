using System.Text.RegularExpressions;

namespace MoneyPenny.Domain.Importing;

/// <summary>Ein Wort mit Ersatzzeichen (�), wie oft es vorkommt und eine vorgeschlagene Korrektur.</summary>
public sealed record DamagedWord(string Word, int Count, string? Suggestion);

/// <summary>Eine Ersetzung "Suchtext → Ersatz".</summary>
public readonly record struct Replacement(string Search, string Replace);

/// <summary>
/// Hilft, durch falschen Zeichensatz beschädigte Umlaute (U+FFFD) zu reparieren. Welcher Buchstabe ursprünglich
/// dastand, ist verloren; Vorschläge stammen aus bereits korrekt vorhandenen Wörtern (eigene Buchungen)
/// und einer kleinen Liste typischer Begriffe aus Kontoauszügen.
/// </summary>
public static partial class UmlautRepair
{
    public const char Damaged = '�';
    private static readonly char[] UmlautCandidates = ['ä', 'ö', 'ü', 'ß'];

    // Typische Wörter aus Kontoauszügen und Händlernamen, die Umlaute enthalten.
    private static readonly HashSet<string> CommonWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "empfänger", "zahlungsempfänger", "umsätze", "umsatz", "gebühr", "gebühren", "monatsgebühr", "kontoführung",
        "kontoführungsgebühr", "überweisung", "übertrag", "dauerüberweisung", "rücküberweisung", "rückerstattung",
        "rückbuchung", "rückzahlung", "rückgabe", "bestätigung", "kündigung", "verfügung", "gültig", "jährlich",
        "jährliche", "vierteljährlich", "halbjährlich", "prämie", "beiträge", "gutschrift", "ausländisch", "währung",
        "geldautomat", "kartenzahlung", "bäckerei", "metzgerei", "getränke", "gemüse", "möbel", "frühstück", "bücher",
        "bücherei", "schlüssel", "straße", "söhne", "gärtnerei", "brötchen", "küche", "größe", "müller", "schröder", "schäfer", "köhler", "krüger", "böhm", "jäger",
        "münchen", "köln", "düsseldorf", "nürnberg", "würzburg", "lübeck", "göttingen", "saarbrücken", "osnabrück",
        "fürth", "tübingen", "lüneburg", "mülheim", "gütersloh", "lüdenscheid", "solingen",
    };

    [GeneratedRegex(@"[\p{L}\p{N}�]+")]
    private static partial Regex WordPattern();

    /// <summary>Alle beschädigten Wörter der Texte mit Häufigkeit und Vorschlag, häufigste zuerst.</summary>
    public static IReadOnlyList<DamagedWord> Analyze(IEnumerable<string?> texts, IEnumerable<string?> vocabularyTexts)
    {
        var damaged = Words(texts).Where(w => w.Contains(Damaged))
            .GroupBy(w => w, StringComparer.Ordinal)
            .Select(g => (Word: g.Key, Count: g.Count()))
            .ToList();
        if (damaged.Count == 0)
        {
            return [];
        }

        var vocabulary = Words(vocabularyTexts).Where(w => !w.Contains(Damaged) && w.Length > 1)
            .GroupBy(w => w, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return damaged
            .Select(d => new DamagedWord(d.Word, d.Count, Suggest(d.Word, vocabulary)))
            .OrderByDescending(d => d.Count).ThenBy(d => d.Word, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>Wendet Ersetzungen an (längste Suchtexte zuerst, Groß-/Kleinschreibung exakt).</summary>
    public static string Apply(string text, IReadOnlyCollection<Replacement> replacements)
    {
        if (string.IsNullOrEmpty(text) || replacements.Count == 0 || text.IndexOf(Damaged) < 0)
        {
            return text;
        }
        foreach (var r in replacements.OrderByDescending(r => r.Search.Length))
        {
            text = text.Replace(r.Search, r.Replace, StringComparison.Ordinal);
        }
        return text;
    }

    /// <summary>
    /// Sucht ein bekanntes Wort, das an den beschädigten Stellen beliebige Zeichen hat und sonst übereinstimmt.
    /// Die Schreibweise (z. B. GROSS) des beschädigten Wortes bleibt erhalten.
    /// </summary>
    public static string? Suggest(string damagedWord, IReadOnlyDictionary<string, int> vocabulary)
    {
        var fromVocabulary = vocabulary
            .Where(v => Fits(damagedWord, v.Key))
            .OrderByDescending(v => v.Value)
            .Select(v => v.Key)
            .FirstOrDefault();
        var candidate = fromVocabulary ?? Variants(damagedWord).FirstOrDefault(CommonWords.Contains);
        return candidate is null ? null : MatchCase(candidate, damagedWord);
    }

    private static IEnumerable<string> Words(IEnumerable<string?> texts) =>
        texts.Where(t => !string.IsNullOrEmpty(t)).SelectMany(t => WordPattern().Matches(t!).Select(m => m.Value));

    private static bool Fits(string damaged, string word)
    {
        if (damaged.Length != word.Length)
        {
            return false;
        }
        for (var i = 0; i < damaged.Length; i++)
        {
            if (damaged[i] == Damaged)
            {
                if (char.IsAsciiLetterOrDigit(word[i]))
                {
                    return false; // An beschädigten Stellen standen Nicht-ASCII-Zeichen (Umlaute, ß).
                }
            }
            else if (char.ToUpperInvariant(damaged[i]) != char.ToUpperInvariant(word[i]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Alle Kombinationen aus ä/ö/ü/ß an den beschädigten Stellen (bei höchstens drei Stellen).</summary>
    private static IEnumerable<string> Variants(string damaged)
    {
        var positions = damaged.Select((c, i) => (c, i)).Where(x => x.c == Damaged).Select(x => x.i).ToList();
        if (positions.Count is 0 or > 3)
        {
            yield break;
        }

        var chars = damaged.ToCharArray();
        var total = (int)Math.Pow(UmlautCandidates.Length, positions.Count);
        for (var n = 0; n < total; n++)
        {
            var rest = n;
            foreach (var position in positions)
            {
                chars[position] = UmlautCandidates[rest % UmlautCandidates.Length];
                rest /= UmlautCandidates.Length;
            }
            yield return new string(chars);
        }
    }

    private static string MatchCase(string candidate, string template)
    {
        var letters = template.Where(char.IsLetter).ToList();
        if (letters.Count > 0 && letters.All(char.IsUpper))
        {
            return candidate.ToUpperInvariant();
        }
        if (letters.Count > 0 && char.IsUpper(template.First(char.IsLetter)))
        {
            return char.ToUpperInvariant(candidate[0]) + candidate[1..];
        }
        return candidate;
    }
}
