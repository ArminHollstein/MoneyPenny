using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Domain.Tests;

/// <summary>Ähnliche Bontexte werden als Vorschlag erkannt – echte Unterschiede (Zahlen, Sorte) nicht.</summary>
public class ArticleSimilarityTests
{
    private const string Shop = "MUSTERMARKT";

    private static string Key(string text) => ArticleKey.Normalize(text);

    private static Article Article(int id, string text, string? merchant = Shop)
    {
        var article = Domain.Receipts.Article.Create(text, merchant, null);
        article.Id = id;
        return article;
    }

    [Theory]
    [InlineData("H-Milch", "HMILCH", ArticleSimilarityReason.Spacing)]
    [InlineData("Bio Tomatenm.", "BIO TOMATENMARK", ArticleSimilarityReason.Abbreviation)]
    [InlineData("Lauchzwieb. Bund", "Lauchzwiebeln Bund", ArticleSimilarityReason.Abbreviation)]
    [InlineData("Apfel gron", "Apfel grün", ArticleSimilarityReason.Typo)]
    [InlineData("Bananen", "Banane", ArticleSimilarityReason.Abbreviation)]
    [InlineData("Milch 1,5% 1L", "MILK 1,5%", ArticleSimilarityReason.Typo)]
    public void SimilarTexts_AreRecognized(string a, string b, ArticleSimilarityReason reason) =>
        Assert.Equal(reason, ArticleSimilarity.Compare(Key(a), Key(b)));

    [Theory]
    [InlineData("Milch 1,5%", "Milch 3,5%")]      // Fettgehalt
    [InlineData("Cola 0,5", "Cola 0,33")]
    [InlineData("Apfel rot", "Apfel grün")]        // Sorte
    [InlineData("Apfel gron", "Apfel rot")]        // Lesefehler von „grün“, aber anderer Anfangsbuchstabe als „rot“
    [InlineData("Paprika rot", "Paprika gelb")]
    [InlineData("Apfelsaft", "Apfelmus")]
    [InlineData("Weizenmehl", "Roggenmehl")]
    [InlineData("Butter", "Buttermilch")]          // Abkürzung deckt zu wenig ab
    [InlineData("Kartoffel", "Kartoffelsalat")]
    [InlineData("Bio Milch", "Bio Milchreis")]
    [InlineData("Eis", "Ei")]                      // zu kurz
    [InlineData("Tee", "Tees")]
    [InlineData("Ka Brot", "Kaese Brot")]          // Abkürzung zu kurz: KA
    public void DifferentTexts_AreNotSimilar(string a, string b) =>
        Assert.Null(ArticleSimilarity.Compare(Key(a), Key(b)));

    [Fact]
    public void SameKey_IsNotSimilarButEqual() =>
        Assert.Null(ArticleSimilarity.Compare(Key("JA! H-Milch 1L"), Key("JA H MILCH")));

    [Fact]
    public void FindSimilar_ReturnsArticleOfTheSameMerchantOnly()
    {
        var elsewhere = Article(1, "Apfel grün", "ANDERER MARKT");
        var here = Article(2, "Apfel grün");

        var similar = ArticleSimilarity.FindSimilar(Key("Apfel gron"), Shop, [elsewhere, here]);

        Assert.Equal(2, similar!.Article.Id);
        Assert.Equal(("APFEL GRUEN", ArticleSimilarityReason.Typo), (similar.MatchedKey, similar.Reason));
        Assert.Null(ArticleSimilarity.FindSimilar(Key("Apfel gron"), "DRITTER MARKT", [elsewhere, here]));
    }

    [Fact]
    public void FindSimilar_NothingWhenAnArticleKnowsTheKeyExactly()
    {
        var exact = Article(1, "Apfel gron");
        var similar = Article(2, "Apfel grün");

        Assert.Null(ArticleSimilarity.FindSimilar(Key("Apfel gron"), Shop, [exact, similar]));
    }

    [Fact]
    public void FindSimilar_ComparesAliasesOfMergedArticles()
    {
        var target = Article(1, "Tomatenmark");
        target.AbsorbKeysOf(Article(2, "Bio Tomatenmark"));

        var similar = ArticleSimilarity.FindSimilar(Key("Bio Tomatenm."), Shop, [target]);

        Assert.Equal((1, "BIO TOMATENMARK", ArticleSimilarityReason.Abbreviation),
            (similar!.Article.Id, similar.MatchedKey, similar.Reason));
    }

    [Fact]
    public void FindSimilar_PrefersSpacingOverAbbreviationOverTypo_ThenMorePurchases()
    {
        var typo = Article(1, "HMILCK");
        var spacing = Article(2, "H Milch");

        Assert.Equal(2, ArticleSimilarity.FindSimilar(Key("HMILCH"), Shop, [typo, spacing])!.Article.Id);

        var rare = Article(3, "Bananem");
        var frequent = Article(4, "Bananex");
        var purchases = new Dictionary<int, int> { [3] = 1, [4] = 9 };

        var similar = ArticleSimilarity.FindSimilar(Key("Bananen"), Shop, [rare, frequent], a => purchases[a.Id]);

        Assert.Equal(4, similar!.Article.Id);
    }

    [Fact]
    public void FindSimilar_WithoutMerchant_ComparesArticlesWithoutMerchant()
    {
        var any = Article(1, "Apfel grün", merchant: null);

        Assert.Equal(1, ArticleSimilarity.FindSimilar(Key("Apfel gron"), null, [any])!.Article.Id);
        Assert.Null(ArticleSimilarity.FindSimilar(Key("Apfel gron"), Shop, [any]));
    }

    [Fact]
    public void FindPairs_EachPairOnce_PerMerchant_IncludingAliases()
    {
        var milk = Article(1, "H-Milch");
        var together = Article(2, "HMILCH");
        var tomato = Article(3, "Tomatenmark");
        tomato.AbsorbKeysOf(Article(9, "Bio Tomatenmark"));
        var shortened = Article(4, "Bio Tomatenm.");
        var elsewhere = Article(5, "HMILCH", "ANDERER MARKT");

        var pairs = ArticleSimilarity.FindPairs([milk, together, tomato, shortened, elsewhere]);

        Assert.Equal([(1, 2, ArticleSimilarityReason.Spacing), (3, 4, ArticleSimilarityReason.Abbreviation)],
            pairs.Select(p => (p.First.Id, p.Second.Id, p.Reason)));
        Assert.Equal(("BIO TOMATENMARK", "BIO TOMATENM"), (pairs[1].FirstKey, pairs[1].SecondKey));
    }

    [Theory]
    [InlineData("", "", 0)]
    [InlineData("ABC", "ABC", 1)]
    [InlineData("ABCDE", "ABCDX", 0.8)]
    public void TextSimilarity_Ratio(string a, string b, double ratio) =>
        Assert.Equal(ratio, TextSimilarity.Ratio(a, b), 3);
}
