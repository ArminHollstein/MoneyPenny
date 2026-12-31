using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Leere Kategorien finden und entfernen: nur, was weder selbst noch über Unterkategorien verwendet wird.</summary>
public class CategoryCleanupIntegrationTests
{
    private sealed record Ids(int Empty, int EmptyChild, int WithArticleParent, int WithArticle, int WithSplit, int WithRule, int WithBudget);

    private static async Task<Ids> SeedAsync(TestDatabase db)
    {
        var service = new CategoryService(db.Factory);
        Task<int> Create(string name, int? parent = null) =>
            service.SaveAsync(new CategoryDraft(null, name, parent, CategoryDirection.Expense, false, null));

        var empty = await Create("Leer (Test)");
        var emptyChild = await Create("Leer Kind", empty);
        var articleParent = await Create("Mit Artikel (Test)");
        var withArticle = await Create("Artikel Kind", articleParent);
        var withSplit = await Create("Mit Buchung (Test)");
        var withRule = await Create("Mit Regel (Test)");
        var withBudget = await Create("Mit Budget (Test)");

        var account = await db.CreateAccountAsync();
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, account, new DateOnly(2026, 11, 2), null, -5m,
            "Musterladen", null, "Einkauf", null, null, [new SplitLine(-5m, withSplit)], [], ApplyRules: false));

        await using var uow = db.Factory.Create();
        uow.Receipts.AddArticle(Article.Create("Seife", "MUSTERLADEN", withArticle));
        uow.Rules.Add(new CategoryRule { Name = "Musterregel", CategoryId = withRule });
        uow.Budgets.Add(new Budget { CategoryId = withBudget, MonthlyAmount = 50m, ValidFrom = new DateOnly(2026, 1, 1) });
        await uow.SaveChangesAsync();
        return new Ids(empty, emptyChild, articleParent, withArticle, withSplit, withRule, withBudget);
    }

    [Fact]
    public async Task GetUnused_ListsOnlyCategoriesWithoutAnyUseInTheirSubtree_AndNoSystemCategories()
    {
        await using var db = await TestDatabase.CreateAsync();
        var ids = await SeedAsync(db);

        var unused = await new CategoryService(db.Factory).GetUnusedAsync();
        var unusedIds = unused.Select(u => u.Id).ToHashSet();

        Assert.Contains(ids.Empty, unusedIds);
        Assert.Contains(ids.EmptyChild, unusedIds);
        Assert.DoesNotContain(ids.WithArticleParent, unusedIds);
        Assert.DoesNotContain(ids.WithArticle, unusedIds);
        Assert.DoesNotContain(ids.WithSplit, unusedIds);
        Assert.DoesNotContain(ids.WithRule, unusedIds);
        Assert.DoesNotContain(ids.WithBudget, unusedIds);

        var hierarchy = await new CategoryService(db.Factory).GetHierarchyAsync();
        Assert.All(unused, u => Assert.False(hierarchy.Find(u.Id)!.IsSystem));
        Assert.Equal("Leer (Test) › Leer Kind", unused.Single(u => u.Id == ids.EmptyChild).Path);
        Assert.Equal(1, unused.Single(u => u.Id == ids.EmptyChild).Depth);
    }

    [Fact]
    public async Task DeleteUnused_KeepsParentsWhoseChildrenStay_AndSkipsCategoriesThatAreInUse()
    {
        await using var db = await TestDatabase.CreateAsync();
        var ids = await SeedAsync(db);
        var service = new CategoryService(db.Factory);

        Assert.Equal(0, await service.DeleteUnusedAsync([ids.Empty]));

        Assert.Equal(2, await service.DeleteUnusedAsync([ids.Empty, ids.EmptyChild, ids.WithSplit, ids.WithArticleParent]));

        var hierarchy = await service.GetHierarchyAsync();
        Assert.Null(hierarchy.Find(ids.Empty));
        Assert.Null(hierarchy.Find(ids.EmptyChild));
        Assert.NotNull(hierarchy.Find(ids.WithSplit));
        Assert.NotNull(hierarchy.Find(ids.WithArticleParent));
    }
}
