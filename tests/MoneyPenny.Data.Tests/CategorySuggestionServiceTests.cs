using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class CategorySuggestionServiceTests
{
    private static async Task<int> SaveAsync(TestDatabase db, int account, DateOnly date, string counterparty, int? category,
        decimal amount = -20m) =>
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, account, date, null, amount, counterparty, null,
            "Einkauf", null, null, [new SplitLine(amount, category)], [], ApplyRules: false));

    private static async Task<int> CategoryIdAsync(TestDatabase db) =>
        (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == "Gehalt").Id;

    [Fact]
    public async Task SuggestForTransaction_UsesHistoryOfSameCounterparty()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var category = await CategoryIdAsync(db);
        await SaveAsync(db, account, new DateOnly(2026, 9, 1), "Muster Markt 123", category);
        await SaveAsync(db, account, new DateOnly(2026, 10, 1), "MUSTER MARKT", category);
        var open = await SaveAsync(db, account, new DateOnly(2026, 11, 1), "Muster Markt 99", null);

        var suggestion = await new CategorySuggestionService(db.Factory).SuggestForTransactionAsync(open);

        Assert.NotNull(suggestion);
        Assert.Equal(category, suggestion.CategoryId);
        Assert.Equal(SuggestionSource.Counterparty, suggestion.Source);
        Assert.Equal(2, suggestion.Matching);
        Assert.Equal(2, suggestion.Total);
    }

    [Fact]
    public async Task SuggestForTransaction_IsNullForCategorizedOrUnknownTransactionOrWithoutHistory()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var category = await CategoryIdAsync(db);
        var service = new CategorySuggestionService(db.Factory);
        var categorized = await SaveAsync(db, account, new DateOnly(2026, 9, 1), "Muster Markt", category);
        var open = await SaveAsync(db, account, new DateOnly(2026, 11, 1), "Ganz Neu GmbH", null);

        Assert.Null(await service.SuggestForTransactionAsync(categorized));
        Assert.Null(await service.SuggestForTransactionAsync(open));
        Assert.Null(await service.SuggestForTransactionAsync(9999));
    }

    [Fact]
    public async Task CreateSuggester_SuggestsForBookingFactsFromOneLoadedLearningBase()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var category = await CategoryIdAsync(db);
        await SaveAsync(db, account, new DateOnly(2026, 9, 1), "Muster Markt", category);
        await SaveAsync(db, account, new DateOnly(2026, 10, 1), "Muster Markt", category);
        var service = new CategorySuggestionService(db.Factory);

        var suggester = await service.CreateSuggesterAsync();
        var known = suggester.Suggest(new BookingFacts(new DateOnly(2026, 11, 2), -5m, "Muster Markt", null, "", null));
        var unknown = suggester.Suggest(new BookingFacts(new DateOnly(2026, 11, 2), -5m, "Anderer Laden", null, "", null));

        Assert.Equal(category, known?.CategoryId);
        Assert.Null(unknown);
        var viaService = await service.SuggestAsync(new BookingFacts(new DateOnly(2026, 11, 2), -5m, "Muster Markt", null, "", null));
        Assert.Equal(category, viaService?.CategoryId);
    }
}
