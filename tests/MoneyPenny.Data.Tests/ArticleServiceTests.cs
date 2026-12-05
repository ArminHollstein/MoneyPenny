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
        Assert.Equal([(-3.09m, (int?)drugstore)], await SplitsAsync(db, first));
        Assert.Equal("Frischmilch", (await service.GetOverviewAsync()).Single(a => a.Id == milk).Name);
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
        Assert.Equal([(-3.19m, (int?)food)], await SplitsAsync(db, second));
        await Assert.ThrowsAsync<DomainException>(() => service.MergeAsync(milk, milk, false));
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
