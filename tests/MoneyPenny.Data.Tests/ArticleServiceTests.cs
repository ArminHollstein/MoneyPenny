using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Artikelpflege mit erfundenen Bons: Übersicht, Preisverlauf, Umbenennen, Zusammenführen, Neuaufteilen.</summary>
public class ArticleServiceTests
{
    private static readonly DateOnly Day = new(2026, 11, 28);

    private static async Task<int> AddArticleAsync(TestDatabase db, string text, string? merchant = "MUSTERLADEN")
    {
        await using var uow = db.Factory.Create();
        var article = Article.Create(text, merchant, null);
        uow.Receipts.AddArticle(article);
        await uow.SaveChangesAsync();
        return article.Id;
    }

    [Fact]
    public async Task PossibleDuplicates_AreFoundPerMerchant_AndADismissedPairStaysAway()
    {
        await using var db = await TestDatabase.CreateAsync();
        var apple = await AddArticleAsync(db, "Apfel grün");
        var typo = await AddArticleAsync(db, "Apfel gron");
        await AddArticleAsync(db, "Apfel grün", "ANDERER MARKT");
        await AddArticleAsync(db, "Apfel rot");
        var milk = await AddArticleAsync(db, "H-Milch");
        var milkTogether = await AddArticleAsync(db, "HMILCH");
        var service = new ArticleService(db.Factory);

        var found = await service.GetPossibleDuplicatesAsync();

        Assert.Equal([(milk, milkTogether, ArticleSimilarityReason.Spacing), (apple, typo, ArticleSimilarityReason.Typo)],
            found.Select(p => (p.FirstArticleId, p.SecondArticleId, p.Reason)));
        Assert.Equal(("APFEL GRUEN", "APFEL GRON"), (found[1].FirstReceiptText, found[1].SecondReceiptText));

        await service.DismissDuplicateAsync(typo, apple);
        await service.DismissDuplicateAsync(apple, typo); // zweimal schadet nicht

        Assert.Equal([milk], (await service.GetPossibleDuplicatesAsync()).Select(p => p.FirstArticleId));
    }

    [Fact]
    public async Task DismissedPair_DisappearsWithTheMergedArticle()
    {
        await using var db = await TestDatabase.CreateAsync();
        var apple = await AddArticleAsync(db, "Apfel grün");
        var typo = await AddArticleAsync(db, "Apfel gron");
        var service = new ArticleService(db.Factory);
        await service.DismissDuplicateAsync(apple, typo);

        await service.MergeManyAsync([typo], apple, null, resplitLinked: false);

        await using var uow = db.Factory.Create();
        Assert.Empty(await uow.Receipts.GetDismissedArticlePairsAsync());
        await Assert.ThrowsAsync<DomainException>(() => service.DismissDuplicateAsync(apple, typo));
    }

    private static async Task<(int Food, int Drugstore)> CategoriesAsync(TestDatabase db)
    {
        var all = (await new CategoryService(db.Factory).GetHierarchyAsync()).All;
        return (all.First(c => c.Name == "Lebensmittel").Id, all.First(c => c.Name == "Drogerie").Id);
    }

    /// <summary>Zwei Bons beim Musterladen, beide mit Buchung verknüpft: Milch (zweimal, Preis steigt), Seife und „H-MILCH“.</summary>
    private static async Task<(int Milk, int Soap, int OtherMilk, int FirstTransaction, int SecondTransaction)> SeedAsync(TestDatabase db,
        int food, int drugstore)
    {
        var account = await db.CreateAccountAsync();
        var transactions = new TransactionService(db.Factory);
        async Task<int> Book(DateOnly date, decimal amount) => await transactions.SaveAsync(new TransactionDraft(null, account, date, null,
            amount, "Musterladen", null, "Einkauf", null, null, [new SplitLine(amount, null)], [], ApplyRules: false));
        var first = await Book(Day.AddDays(-30), -3.09m);
        var second = await Book(Day, -3.19m);

        await using var uow = db.Factory.Create();
        var milk = Article.Create("Milch 1,5%", "MUSTERLADEN", food);
        var soap = Article.Create("Seife", "MUSTERLADEN", drugstore);
        var otherMilk = Article.Create("H-MILCH", "MUSTERLADEN", drugstore);
        foreach (var article in new[] { milk, soap, otherMilk })
        {
            uow.Receipts.AddArticle(article);
        }
        var older = Receipt.Create("Musterladen", Day.AddDays(-30), 3.09m);
        older.TransactionId = first;
        older.AddItem("MILCH 1,5%", 1.09m, milk);
        older.AddItem("SEIFE", 2.00m, soap);
        var newer = Receipt.Create("Musterladen", Day, 3.19m);
        newer.TransactionId = second;
        newer.AddItem("MILCH 1,5%", 2.38m, milk, quantity: 2, unitPrice: 1.19m);
        newer.AddItem("H-MILCH", 0.81m, otherMilk, quantity: 0.75m);
        uow.Receipts.Add(older);
        uow.Receipts.Add(newer);
        await uow.SaveChangesAsync();
        return (milk.Id, soap.Id, otherMilk.Id, first, second);
    }

    private static async Task<IReadOnlyList<(decimal, int?)>> SplitsAsync(TestDatabase db, int transactionId)
    {
        await using var uow = db.Factory.Create();
        return (await uow.Transactions.FindAsync(transactionId))!.Splits.OrderBy(s => s.Id).Select(s => (s.Amount, s.CategoryId)).ToList();
    }

    [Fact]
    public async Task Overview_And_PriceHistory()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var (milk, _, otherMilk, _, _) = await SeedAsync(db, food, drugstore);
        var service = new ArticleService(db.Factory);

        var overview = (await service.GetOverviewAsync()).ToDictionary(a => a.Id);
        var history = await service.GetPurchasesAsync(milk);

        Assert.Equal((2, 3.47m, (DateOnly?)Day, (decimal?)1.19m), (overview[milk].Purchases, overview[milk].Spent, overview[milk].LastPurchase,
            overview[milk].LastUnitPrice));
        Assert.Equal([(Day.AddDays(-30), 1.09m), (Day, 1.19m)], history.Select(p => (p.Date, p.UnitPrice)));
        Assert.Equal(1.08m, overview[otherMilk].LastUnitPrice); // 0,81 € für 0,75 kg
    }

    [Fact]
    public async Task Save_RenamesAndRecategorizes_ResplittingLinkedTransactionsOnlyWhenAsked()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var (milk, _, _, first, _) = await SeedAsync(db, food, drugstore);
        var service = new ArticleService(db.Factory);
        Assert.Equal(2, await service.CountLinkedAsync(milk));

        Assert.Equal(0, await service.SaveAsync(milk, "Frischmilch", drugstore, resplitLinked: false));
        Assert.Equal([(-3.09m, (int?)null)], await SplitsAsync(db, first));

        Assert.Equal(2, await service.SaveAsync(milk, "Frischmilch", drugstore, resplitLinked: true));
        Assert.Equal([(-1.09m, (int?)drugstore), (-2.00m, drugstore)], await SplitsAsync(db, first));
        Assert.Equal("Frischmilch", (await service.GetOverviewAsync()).Single(a => a.Id == milk).Name);
    }

    [Fact]
    public async Task AssignCategory_SetsCategoryOfAllArticles_AndResplitsEachLinkedTransactionOnce()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var (milk, soap, otherMilk, first, second) = await SeedAsync(db, food, drugstore);
        var service = new ArticleService(db.Factory);
        Assert.Equal(2, await service.CountLinkedAsync([milk, otherMilk]));

        Assert.Empty(await service.AssignCategoryAsync([milk, otherMilk], drugstore, resplitLinked: false));
        Assert.Equal([(-3.19m, (int?)null)], await SplitsAsync(db, second));

        Assert.Equal([first, second], (await service.AssignCategoryAsync([milk, otherMilk], food, resplitLinked: true)).Order());
        var overview = (await service.GetOverviewAsync()).ToDictionary(a => a.Id);
        Assert.Equal((food, food, drugstore), (overview[milk].CategoryId, overview[otherMilk].CategoryId, overview[soap].CategoryId));
        Assert.Equal([(-2.38m, (int?)food), (-0.81m, food)], await SplitsAsync(db, second));
        Assert.Equal([(-2.00m, (int?)drugstore), (-1.09m, (int?)food)], (await SplitsAsync(db, first)).Order());
        Assert.Empty(await service.AssignCategoryAsync([], food, resplitLinked: true));
    }

    [Fact]
    public async Task Merge_MovesPurchasesToTarget_DeletesSource_AndResplits()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var (milk, _, otherMilk, _, second) = await SeedAsync(db, food, drugstore);
        var service = new ArticleService(db.Factory);

        var resplit = await service.MergeAsync(otherMilk, milk, resplitLinked: true);

        var overview = await service.GetOverviewAsync();
        Assert.DoesNotContain(overview, a => a.Id == otherMilk);
        Assert.Equal(3, overview.Single(a => a.Id == milk).Purchases);
        Assert.Equal(2, resplit);
        Assert.Equal([(-2.38m, (int?)food), (-0.81m, food)], await SplitsAsync(db, second));
        await Assert.ThrowsAsync<DomainException>(() => service.MergeAsync(milk, milk, false));
    }

    [Fact]
    public async Task MergeMany_MovesAllPurchases_RenamesTarget_KeepsItsCategory_AndRemembersReceiptTexts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var (milk, soap, otherMilk, first, second) = await SeedAsync(db, food, drugstore);
        var service = new ArticleService(db.Factory);

        var resplit = await service.MergeManyAsync([otherMilk, soap, milk], milk, "Einkauf allgemein", resplitLinked: true);

        var merged = Assert.Single(await service.GetOverviewAsync());
        Assert.Equal((milk, "Einkauf allgemein", (int?)food, 4), (merged.Id, merged.Name, merged.CategoryId, merged.Purchases));
        Assert.Equal(["H MILCH", "SEIFE"], merged.AlsoRecognized);
        Assert.Equal([first, second], resplit.Order());
        Assert.Equal([(-1.09m, (int?)food), (-2.00m, food)], await SplitsAsync(db, first));
        await Assert.ThrowsAsync<DomainException>(() => service.MergeManyAsync([milk], milk, null, false));
    }

    [Fact]
    public async Task DeleteUnused_RemovesArticlesWithoutPurchases_AndRefusesArticlesStillOnReceipts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var (milk, _, _, _, _) = await SeedAsync(db, food, drugstore);
        int leftover;
        await using (var uow = db.Factory.Create())
        {
            var article = Article.Create("XXXX", "MUSTERLADEN", null);
            uow.Receipts.AddArticle(article);
            await uow.SaveChangesAsync();
            leftover = article.Id;
        }
        var service = new ArticleService(db.Factory);

        var error = await Assert.ThrowsAsync<DomainException>(() => service.DeleteUnusedAsync([leftover, milk]));
        Assert.Contains("Milch 1,5%", error.Message);
        Assert.Equal(4, (await service.GetOverviewAsync()).Count);

        Assert.Equal(1, await service.DeleteUnusedAsync([leftover]));
        Assert.DoesNotContain(await service.GetOverviewAsync(), a => a.Id == leftover);
    }

    [Fact]
    public async Task CategoryUsage_CountsArticles()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        await SeedAsync(db, food, drugstore);

        await using var uow = db.Factory.Create();
        var usage = await uow.Categories.GetUsageAsync([drugstore]);

        Assert.Equal(2, usage.Articles);
        Assert.True(usage.IsUsed);
    }
}
