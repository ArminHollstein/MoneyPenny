using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Domain.Tests;

/// <summary>Zusammengeführte Artikel erkennen die Bontexte der aufgenommenen Artikel wieder.</summary>
public class ArticleAliasTests
{
    [Fact]
    public void AbsorbKeysOf_TakesOverKeyAndAliasesOfSource_WithoutDuplicates()
    {
        var target = Article.Create("Milch 1,5%", "MUSTERLADEN", null);
        var middle = Article.Create("H-MILCH", "MUSTERLADEN", null);
        var other = Article.Create("Haltbare Milch", null, null);
        middle.AbsorbKeysOf(other);

        target.AbsorbKeysOf(middle);
        target.AbsorbKeysOf(middle);

        Assert.Equal([("H MILCH", "MUSTERLADEN"), ("HALTBARE MILCH", null)], target.Aliases.Select(a => (a.Key, a.MerchantKey)));
        Assert.True(target.Matches("H MILCH", "MUSTERLADEN"));
        Assert.False(target.Matches("H MILCH", "ANDERER MARKT"));
        Assert.True(target.Matches("HALTBARE MILCH", null));
        Assert.True(target.HasKey("H MILCH"));
        Assert.Throws<DomainException>(() => target.AbsorbKeysOf(target));
    }

    [Fact]
    public void LearnReceiptText_AddsTheTextOnce_AndNotTheOwnKey()
    {
        var milk = Article.Create("Vollmilch", "MUSTERLADEN", null);

        Assert.True(milk.LearnReceiptText("MILCH 3,5% 1L", "MUSTERLADEN"));
        Assert.False(milk.LearnReceiptText("Milch 3,5%", "MUSTERLADEN"));
        Assert.False(milk.LearnReceiptText("VOLLMILCH", "MUSTERLADEN"));
        Assert.False(milk.LearnReceiptText("  ", "MUSTERLADEN"));

        Assert.Equal([("MILCH 3,5%", "MUSTERLADEN")], milk.Aliases.Select(a => (a.Key, a.MerchantKey)));
        Assert.True(milk.KnowsAsAlias("MILCH 3,5%", "MUSTERLADEN"));
    }

    [Fact]
    public void LearnReceiptText_ArticleWithoutMerchant_LearnsForAllMerchants()
    {
        var soap = Article.Create("Seife", null, null);

        soap.LearnReceiptText("FLUESSIGSEIFE", "MUSTERLADEN");

        Assert.True(soap.Matches("FLUESSIGSEIFE", null));
    }

    [Fact]
    public void FindByKey_LearnedTextBeatsTheOriginalKeyOfAnotherArticle()
    {
        var original = Article.Create("Milch 3,5%", "MUSTERLADEN", null);
        var chosen = Article.Create("Vollmilch", "MUSTERLADEN", null);

        Assert.Same(original, Article.FindByKey([original, chosen], "MILCH 3,5%", "MUSTERLADEN"));

        chosen.LearnReceiptText("Milch 3,5%", "MUSTERLADEN");

        Assert.Same(chosen, Article.FindByKey([original, chosen], "MILCH 3,5%", "MUSTERLADEN"));
        Assert.Null(Article.FindByKey([original, chosen], "MILCH 3,5%", "ANDERER MARKT"));

        chosen.ForgetAlias("MILCH 3,5%", "MUSTERLADEN");

        Assert.Same(original, Article.FindByKey([original, chosen], "MILCH 3,5%", "MUSTERLADEN"));
    }

    [Fact]
    public void AbsorbKeysOf_SkipsOwnKey()
    {
        var target = Article.Create("Seife", "MUSTERLADEN", null);
        var twin = Article.Create("SEIFE", "MUSTERLADEN", null);

        target.AbsorbKeysOf(twin);

        Assert.Empty(target.Aliases);
    }
}
