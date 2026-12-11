using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.App;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Platform.Logging;

namespace MoneyPenny.App.Tests;

public sealed class TransactionEditorSuggestionTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"moneypenny-apptest-{Guid.NewGuid():N}.db");
    private ServiceProvider _provider = null!;
    private int _accountId;
    private int _categoryId;

    public async ValueTask InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new FileLoggerProvider(Path.Combine(Path.GetTempPath(), "MoneyPenny.App.Tests")));
        services.AddMoneyPennyApp(new StartupOptions(_dbPath, null));
        _provider = services.BuildServiceProvider();

        await _provider.GetRequiredService<IDatabaseSession>().CreateAsync("Test-Passwort 1");
        var bankId = (await _provider.GetRequiredService<BankService>().GetAllAsync()).First().Id;
        _accountId = await _provider.GetRequiredService<AccountService>().SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, AccountType.Checking, null, "EUR", 1000m, new DateOnly(2026, 1, 1), null, null, null, null));
        _categoryId = (await _provider.GetRequiredService<CategoryService>().GetHierarchyAsync()).All.First().Id;

        var transactions = _provider.GetRequiredService<TransactionService>();
        foreach (var month in new[] { 9, 10 })
        {
            await transactions.SaveAsync(new TransactionDraft(null, _accountId, new DateOnly(2026, month, 1), null, -20m, "Muster Markt 123", null,
                "Einkauf", null, null, [new SplitLine(-20m, _categoryId)], [], ApplyRules: false));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    private async Task<TransactionEditorViewModel> OpenNewAsync()
    {
        var editor = _provider.GetRequiredService<TransactionEditorViewModel>();
        await editor.InitializeAsync(null, _accountId);
        return editor;
    }

    [Fact]
    public async Task SplitBooking_CategoryCreatedElsewhereAfterOpening_IsShownAndKeptOnSave()
    {
        var transactions = _provider.GetRequiredService<TransactionService>();
        var id = await transactions.SaveAsync(new TransactionDraft(null, _accountId, new DateOnly(2026, 11, 1), null, -30m, "Muster Markt 123", null,
            "Kassenbon", null, null, [new SplitLine(-20m, _categoryId), new SplitLine(-10m, null)], [], ApplyRules: false));
        var editor = _provider.GetRequiredService<TransactionEditorViewModel>();
        await editor.InitializeAsync(id, _accountId);

        // Wie im Bon-Dialog: neue Kategorie anlegen und die Buchung danach neu aufteilen.
        var created = await _provider.GetRequiredService<CategoryService>().SaveAsync(
            new CategoryDraft(null, "Neu im Bon", null, CategoryDirection.Expense, false, "#22C55E"));
        await transactions.SaveAsync(new TransactionDraft(id, _accountId, new DateOnly(2026, 11, 1), null, -30m, "Muster Markt 123", null,
            "Kassenbon", null, null, [new SplitLine(-20m, _categoryId), new SplitLine(-10m, created)], [], ApplyRules: false));
        await editor.ReloadAfterReceiptChangeAsync(id);

        Assert.Contains(editor.SplitLines, l => l.SelectedCategory?.Id == created && l.SelectedCategory.Name == "Neu im Bon");
        await editor.SaveCommand.ExecuteAsync(null);
        var saved = (await transactions.GetAsync(id))!.Transaction.Splits.Select(s => s.CategoryId);
        Assert.Contains(created, saved.Cast<int?>());
    }

    [Fact]
    public async Task NewBooking_ShowsSuggestionFromCurrentInput()
    {
        var editor = await OpenNewAsync();
        Assert.False(editor.HasSuggestion);

        editor.Counterparty = "Muster Markt 77";
        editor.AmountText = "12,50";
        await editor.UpdateSuggestionAsync();

        Assert.True(editor.HasSuggestion);
        Assert.StartsWith("Vorschlag: ", editor.SuggestionText);
        Assert.Contains("2 von 2 Buchungen bei dieser Gegenseite", editor.SuggestionText);
    }

    [Fact]
    public async Task NewBooking_OppositeDirectionOrUnknownCounterparty_ShowsNoSuggestion()
    {
        var editor = await OpenNewAsync();
        editor.Counterparty = "Muster Markt 77";
        editor.AmountText = "12,50";

        editor.IsExpense = false;
        await editor.UpdateSuggestionAsync();
        Assert.False(editor.HasSuggestion);

        editor.IsExpense = true;
        editor.Counterparty = "Ganz Neu GmbH";
        await editor.UpdateSuggestionAsync();
        Assert.False(editor.HasSuggestion);
    }

    [Fact]
    public async Task NewBooking_ChoosingCategoryOrSplittingHidesSuggestion()
    {
        var editor = await OpenNewAsync();
        editor.Counterparty = "Muster Markt 77";
        editor.AmountText = "12,50";
        await editor.UpdateSuggestionAsync();
        Assert.True(editor.HasSuggestion);

        editor.SelectedCategory = editor.Categories.First(c => c.Id == _categoryId);
        Assert.False(editor.HasSuggestion);
        await editor.UpdateSuggestionAsync();
        Assert.False(editor.HasSuggestion);

        editor.SelectedCategory = LookupService.NoCategory;
        await editor.UpdateSuggestionAsync();
        Assert.True(editor.HasSuggestion);

        editor.IsSplit = true;
        Assert.False(editor.HasSuggestion);
    }
}
