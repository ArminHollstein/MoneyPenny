using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.App;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Platform.Logging;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.App.Tests;

public sealed class TransactionBulkEditorViewModelTests : IAsyncLifetime
{
    private static readonly DateOnly Nov1 = new(2026, 11, 1);

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"moneypenny-apptest-{Guid.NewGuid():N}.db");
    private ServiceProvider _provider = null!;
    private TransactionService _transactions = null!;
    private int _accountId;

    public async ValueTask InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new FileLoggerProvider(Path.Combine(Path.GetTempPath(), "MoneyPenny.App.Tests")));
        services.AddMoneyPennyApp(new StartupOptions(_dbPath, null));
        _provider = services.BuildServiceProvider();

        await _provider.GetRequiredService<IDatabaseSession>().CreateAsync("Test-Passwort 1");
        _transactions = _provider.GetRequiredService<TransactionService>();
        var bankId = (await _provider.GetRequiredService<BankService>().GetAllAsync()).First().Id;
        _accountId = await _provider.GetRequiredService<AccountService>().SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, AccountType.Checking, null, "EUR", 1000m, new DateOnly(2026, 1, 1), null, null, null, null));
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    private Task<int> Add(decimal amount, string? notes = null, params string[] tags) =>
        _transactions.SaveAsync(new TransactionDraft(null, _accountId, Nov1, null, amount, "Händler", null, "Zweck", null, notes,
            [new SplitLine(amount, null)], tags, ApplyRules: false));

    private async Task<TransactionBulkEditorViewModel> OpenAsync(params int[] ids)
    {
        var editor = _provider.GetRequiredService<TransactionBulkEditorViewModel>();
        await editor.InitializeAsync(ids);
        return editor;
    }

    private async Task<(string? Notes, string[] Tags)> ReadAsync(int id)
    {
        var transaction = (await _transactions.GetAsync(id))!.Transaction;
        return (transaction.Notes, transaction.Tags.Select(t => t.Name).Order().ToArray());
    }

    [Fact]
    public async Task Open_WithDifferentValues_ShowsPlaceholdersAndOnlyCommonTags()
    {
        var first = await Add(-10m, "eins", "Urlaub", "Auto");
        var second = await Add(-20m, "zwei", "urlaub");

        var editor = await OpenAsync(first, second);

        Assert.Equal(TransactionBulkEditorViewModel.DifferentPlaceholder, editor.NotesPlaceholder);
        Assert.Null(editor.Notes);
        Assert.Equal("Urlaub", editor.TagsText);
        Assert.StartsWith("2 Buchungen · Summe", editor.Header);
    }

    [Fact]
    public async Task NotesPlaceholder_WarnsAboutDeletionOnceTheFieldWasTouched()
    {
        var editor = await OpenAsync(await Add(-10m, "eins"), await Add(-20m, "zwei"));
        Assert.Equal(TransactionBulkEditorViewModel.DifferentPlaceholder, editor.NotesPlaceholder);

        editor.Notes = "";

        Assert.NotEqual(TransactionBulkEditorViewModel.DifferentPlaceholder, editor.NotesPlaceholder);
        Assert.NotNull(editor.NotesPlaceholder);
    }

    [Fact]
    public async Task Save_WithoutTouchingAnything_ThrowsAndChangesNothing()
    {
        var first = await Add(-10m, "eins");
        var second = await Add(-20m, "zwei");
        var editor = await OpenAsync(first, second);

        editor.SaveCommand.Execute(null);
        await WaitUntilIdle(editor);

        Assert.Equal("Es wurde nichts geändert.", editor.ErrorMessage);
        Assert.Equal("eins", (await ReadAsync(first)).Notes);
        Assert.Equal("zwei", (await ReadAsync(second)).Notes);
    }

    [Fact]
    public async Task Save_OnlyTouchedNotes_ReplacesNotesAndKeepsTags()
    {
        var first = await Add(-10m, "eins", "Auto");
        var second = await Add(-20m, "zwei", "Haus");
        var editor = await OpenAsync(first, second);

        editor.Notes = "gemeinsam";
        editor.SaveCommand.Execute(null);
        await WaitUntilIdle(editor);

        Assert.Null(editor.ErrorMessage);
        var (firstNotes, firstTags) = await ReadAsync(first);
        var (secondNotes, secondTags) = await ReadAsync(second);
        Assert.Equal("gemeinsam", firstNotes);
        Assert.Equal("gemeinsam", secondNotes);
        Assert.Equal(["Auto"], firstTags);
        Assert.Equal(["Haus"], secondTags);
    }

    [Fact]
    public async Task Save_RemovedCommonTag_RemovesItFromAll_AndKeepsIndividualTags()
    {
        var first = await Add(-10m, null, "Urlaub", "Auto");
        var second = await Add(-20m, null, "Urlaub", "Haus");
        var editor = await OpenAsync(first, second);

        editor.TagsText = "Steuer";
        editor.SaveCommand.Execute(null);
        await WaitUntilIdle(editor);

        Assert.Equal([first, second], editor.Result!.ChangedIds.Order());
        Assert.Equal(["Auto", "Steuer"], (await ReadAsync(first)).Tags);
        Assert.Equal(["Haus", "Steuer"], (await ReadAsync(second)).Tags);
    }

    [Fact]
    public async Task Save_ClearingTheNotesField_ClearsNotesOfAll()
    {
        var first = await Add(-10m, "eins");
        var second = await Add(-20m, "zwei");
        var editor = await OpenAsync(first, second);

        editor.Notes = "";
        editor.SaveCommand.Execute(null);
        await WaitUntilIdle(editor);

        Assert.Null((await ReadAsync(first)).Notes);
        Assert.Null((await ReadAsync(second)).Notes);
    }

    [Fact]
    public async Task Open_WithSameCategory_PreselectsItAndDoesNotChangeItOnSave()
    {
        var category = (await _provider.GetRequiredService<LookupService>().GetCategoriesAsync()).First(c => c.Id is not null);
        var first = await Add(-10m);
        var second = await Add(-20m);
        await _transactions.AssignCategoryAsync([first, second], category.Id);
        var editor = await OpenAsync(first, second);

        Assert.Equal(category.Id, editor.SelectedCategory?.Id);
        Assert.Null(editor.CategoryPlaceholder);

        editor.Notes = "x";
        editor.SaveCommand.Execute(null);
        await WaitUntilIdle(editor);

        Assert.Empty(editor.Result!.CategorySkippedIds);
        Assert.Null(editor.AppliedChange!.Category);
    }

    [Fact]
    public async Task Save_TouchedCategory_AppliesIt()
    {
        var category = (await _provider.GetRequiredService<LookupService>().GetCategoriesAsync()).First(c => c.Id is not null);
        var first = await Add(-10m);
        var second = await Add(-20m);
        var editor = await OpenAsync(first, second);

        editor.SelectedCategory = editor.Categories.First(c => c.Id == category.Id);
        editor.SaveCommand.Execute(null);
        await WaitUntilIdle(editor);

        Assert.Equal(category.Id, (await _transactions.GetAsync(first))!.Transaction.SingleCategoryId);
        Assert.Equal(category.Id, (await _transactions.GetAsync(second))!.Transaction.SingleCategoryId);
    }

    private static async Task WaitUntilIdle(EditorViewModel editor)
    {
        // SaveCommand ist ein AsyncRelayCommand; IsBusy zeigt den Lauf an.
        for (var i = 0; i < 200 && (editor.IsBusy || !editor.SaveCommand.CanExecute(null)); i++)
        {
            await Task.Delay(25);
        }
    }
}
