using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Data.Tests;

public class CategoryTaxRelevanceIntegrationTests
{
    [Fact]
    public async Task TaxRelevance_IsSavedAndLoaded_AndDefaultsToFalse()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new CategoryService(db.Factory);

        var spenden = await service.SaveAsync(new CategoryDraft(null, "Spenden (Test)", null, CategoryDirection.Expense, false, null, IsTaxRelevant: true));
        var sonstiges = await service.SaveAsync(new CategoryDraft(null, "Sonstiges (Test)", null, CategoryDirection.Expense, false, null));

        var hierarchy = await service.GetHierarchyAsync();
        Assert.Equal((true, false), (hierarchy.Find(spenden)!.IsTaxRelevant, hierarchy.Find(sonstiges)!.IsTaxRelevant));

        await service.SaveAsync(new CategoryDraft(spenden, "Spenden (Test)", null, CategoryDirection.Expense, false, null, IsTaxRelevant: false));
        Assert.False((await service.GetHierarchyAsync()).Find(spenden)!.IsTaxRelevant);
    }
}
