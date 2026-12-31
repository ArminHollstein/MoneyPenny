using System.Text.RegularExpressions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>Warum zwei Bontexte vermutlich denselben Artikel meinen.</summary>
public enum ArticleSimilarityReason
{
    /// <summary>Gleich bis auf Leerzeichen: „H MILCH“ ↔ „HMILCH“.</summary>
    Spacing,

    /// <summary>Wort für Wort gleich, ein Wort abgekürzt: „BIO TOMATENM“ ↔ „BIO TOMATENMARK“.</summary>
    Abbreviation,

    /// <summary>Wenige Buchstaben anders, etwa ein Lesefehler: „APFEL GRON“ ↔ „APFEL GRUEN“.</summary>
    Typo,
}

/// <summary>Vorhandener Artikel, dessen Bontext einem neuen ähnlich ist; <see cref="MatchedKey"/> ist der verglichene Schlüssel.</summary>
public sealed record SimilarArticle(Article Article, string MatchedKey, ArticleSimilarityReason Reason, double Ratio);

/// <summary>Zwei vorhandene Artikel desselben Händlers mit ähnlichen Bontexten – vermutlich doppelt angelegt.</summary>
public sealed record SimilarArticlePair(Article First, Article Second, string FirstKey, string SecondKey, ArticleSimilarityReason Reason);

/// <summary>
/// Findet zu einem Bontext-Schlüssel (<see cref="ArticleKey.Normalize"/>) einen vorhandenen Artikel desselben Händlers mit
/// <b>ähnlichem</b>, aber nicht gleichem Schlüssel – als Vorschlag, nie als automatische Zuordnung. Abweichende Zahlen
/// („MILCH 1,5%“ ↔ „MILCH 3,5%“) und kurze Schlüssel sind nie ähnlich.
/// </summary>
public static partial class ArticleSimilarity
{
    /// <summary>Höchstens jeder fünfte Buchstabe anders (wie beim Zusammenführen der OCR-Lesarten).</summary>
    public const double MinRatio = 0.8;

    /// <summary>Schlüssel mit weniger Buchstaben werden nie unscharf verglichen („EI“ ↔ „EIS“).</summary>
    public const int MinLetters = 4;

    /// <summary>So lang muss ein abgekürztes Wort mindestens sein.</summary>
    public const int MinAbbreviationLength = 3;

    /// <summary>
    /// Die Abkürzung muss mindestens zwei Drittel des Worts abdecken: „TOMATENM“ ↔ „TOMATENMARK“ ja, „BUTTER“ ↔ „BUTTERMILCH“
    /// oder „KARTOFFEL“ ↔ „KARTOFFELSALAT“ nicht – das sind andere Artikel.
    /// </summary>
    public const double MinAbbreviationShare = 2.0 / 3;

    /// <summary>Wie ähnlich sind zwei Schlüssel? <c>null</c>, wenn gleich oder nicht ähnlich.</summary>
    public static ArticleSimilarityReason? Compare(string a, string b)
    {
        if (a == b || LetterCount(a) < MinLetters || LetterCount(b) < MinLetters || !SameNumbers(a, b))
        {
            return null;
        }
        if (a.Replace(" ", "") == b.Replace(" ", ""))
        {
            return ArticleSimilarityReason.Spacing;
        }
        if (IsAbbreviation(a.Split(' '), b.Split(' ')))
        {
            return ArticleSimilarityReason.Abbreviation;
        }
        return TextSimilarity.Ratio(a, b) >= MinRatio && SameInitials(a.Split(' '), b.Split(' ')) ? ArticleSimilarityReason.Typo : null;
    }

    /// <summary>
    /// Ein Lesefehler trifft selten den ersten Buchstaben: Abweichende Wörter beginnen gleich („GRON“ ↔ „GRUEN“), sonst ist es
    /// eher ein anderes Wort („GRON“ ↔ „ROT“). Bei verschiedener Wortzahl zählt nur der Gesamtvergleich.
    /// </summary>
    private static bool SameInitials(string[] a, string[] b) =>
        a.Length != b.Length || a.Zip(b).All(p => p.First == p.Second || p.First[0] == p.Second[0]);

    /// <summary>
    /// Der ähnlichste Artikel beim Händler: zuerst nach Art (Leerzeichen vor Abkürzung vor Lesefehler), dann nach Ähnlichkeit,
    /// dann nach Zahl der Käufe (<paramref name="purchases"/>). <c>null</c>, wenn ein Artikel den Schlüssel genau kennt –
    /// dann gilt der.
    /// </summary>
    public static SimilarArticle? FindSimilar(string key, string? merchantKey, IEnumerable<Article> articles,
        Func<Article, int>? purchases = null)
    {
        var merchant = string.IsNullOrWhiteSpace(merchantKey) ? null : merchantKey;
        var atMerchant = articles.Where(a => a.MerchantKey == merchant || a.Aliases.Any(x => x.MerchantKey == merchant)).ToList();
        if (key.Length == 0 || atMerchant.Any(a => a.Matches(key, merchant)))
        {
            return null;
        }

        return atMerchant
            .SelectMany(a => KeysOf(a, merchant).Select(k => (Article: a, Key: k, Reason: Compare(key, k))))
            .Where(x => x.Reason is not null)
            .Select(x => new SimilarArticle(x.Article, x.Key, x.Reason!.Value, TextSimilarity.Ratio(key, x.Key)))
            .OrderBy(s => s.Reason)
            .ThenByDescending(s => s.Ratio)
            .ThenByDescending(s => purchases?.Invoke(s.Article) ?? 0)
            .ThenBy(s => s.Article.Id)
            .FirstOrDefault();
    }

    /// <summary>
    /// Alle Paare ähnlicher Artikel je Händler, jedes Paar einmal mit dem besten Grund (wie <see cref="FindSimilar"/>); verglichen
    /// werden die Schlüssel und Aliase beider Artikel beim selben Händler. Sortiert nach Grund und Ähnlichkeit.
    /// </summary>
    public static IReadOnlyList<SimilarArticlePair> FindPairs(IEnumerable<Article> articles)
    {
        var found = new List<(SimilarArticlePair Pair, double Ratio)>();
        foreach (var merchant in articles.SelectMany(a => Merchants(a).Select(m => (Article: a, Merchant: m))).GroupBy(x => x.Merchant))
        {
            var keys = merchant.SelectMany(x => KeysOf(x.Article, merchant.Key).Select(k => (x.Article, Key: k))).ToList();
            for (var i = 0; i < keys.Count; i++)
            {
                for (var j = i + 1; j < keys.Count; j++)
                {
                    var (a, b) = keys[i].Article.Id <= keys[j].Article.Id ? (keys[i], keys[j]) : (keys[j], keys[i]);
                    if (a.Article.Id != b.Article.Id && Compare(a.Key, b.Key) is { } reason)
                    {
                        found.Add((new SimilarArticlePair(a.Article, b.Article, a.Key, b.Key, reason), TextSimilarity.Ratio(a.Key, b.Key)));
                    }
                }
            }
        }

        return found
            .GroupBy(f => (f.Pair.First.Id, f.Pair.Second.Id))
            .Select(g => g.OrderBy(f => f.Pair.Reason).ThenByDescending(f => f.Ratio).First())
            .OrderBy(f => f.Pair.Reason).ThenByDescending(f => f.Ratio).ThenBy(f => f.Pair.First.Id).ThenBy(f => f.Pair.Second.Id)
            .Select(f => f.Pair)
            .ToList();
    }

    private static IEnumerable<string?> Merchants(Article article) =>
        article.Aliases.Select(a => a.MerchantKey).Prepend(article.MerchantKey).Distinct();

    private static IEnumerable<string> KeysOf(Article article, string? merchant) =>
        (article.MerchantKey == merchant ? new[] { article.Key } : [])
        .Concat(article.Aliases.Where(a => a.MerchantKey == merchant).Select(a => a.Key));

    /// <summary>Gleich viele Wörter, jedes gleich oder eines der Anfang des anderen (<see cref="IsPrefix"/>).</summary>
    private static bool IsAbbreviation(string[] a, string[] b) =>
        a.Length == b.Length && a.Zip(b).All(p => p.First == p.Second || IsPrefix(p.First, p.Second) || IsPrefix(p.Second, p.First));

    private static bool IsPrefix(string shorter, string longer) =>
        shorter.Length >= MinAbbreviationLength && shorter.Length >= longer.Length * MinAbbreviationShare
        && longer.StartsWith(shorter, StringComparison.Ordinal);

    private static bool SameNumbers(string a, string b) =>
        Numbers().Matches(a).Select(m => m.Value).SequenceEqual(Numbers().Matches(b).Select(m => m.Value));

    private static int LetterCount(string key) => key.Count(char.IsLetter);

    [GeneratedRegex(@"\d+(,\d+)?")]
    private static partial Regex Numbers();
}
