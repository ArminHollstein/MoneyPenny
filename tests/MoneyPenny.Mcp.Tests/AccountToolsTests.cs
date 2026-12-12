using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Data;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Mcp.Tools;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Tool gegen eine echte, verschlüsselte Datenbank (erfundene Werte); nur Windows Hello ist ein Fake.</summary>
public sealed class AccountToolsTests : IAsyncLifetime
{
    private const string FakeIban = "DE89370400440532013000";
    private const string PrivateNote = "Notiz mit Privatem";
    private const string ContractNumber = "RV-1234567";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"moneypenny-mcp-tools-{Guid.NewGuid():N}")).FullName;
    private readonly List<ServiceProvider> _providers = [];

    private string DatabasePath => Path.Combine(_folder, "moneypenny.db");

    public async ValueTask InitializeAsync()
    {
        var provider = NewProvider();
        await provider.GetRequiredService<IDatabaseSession>().CreateAsync(FakeHelloVault.TestPassword);
        var factory = provider.GetRequiredService<IUnitOfWorkFactory>();
        var accounts = new AccountService(factory);
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var start = new DateOnly(2026, 1, 1);

        await accounts.SaveAsync(new AccountDraft(null, "Girokonto", bankId, AccountType.Checking, FakeIban, "EUR", 1000m, start, null, null, null, PrivateNote));
        await accounts.SaveAsync(new AccountDraft(null, "Tagesgeld", bankId, AccountType.Savings, null, "EUR", 5000m, start, 3.5m, null, null, null));
        await accounts.SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null, "EUR", 8000m, start, null,
            new DateOnly(2055, 3, 1), null, null, ContractNumber));
        var archivedId = await accounts.SaveAsync(new AccountDraft(null, "Altes Konto", bankId, AccountType.Checking, null, "EUR", 10m, start, null, null, null, null));
        await accounts.SetArchivedAsync(archivedId, true);
    }

    public ValueTask DisposeAsync()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
        return ValueTask.CompletedTask;
    }

    private ServiceProvider NewProvider()
    {
        var provider = new ServiceCollection().AddMoneyPennyData(DatabasePath).BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    /// <summary>Wie der Server: eigene Dienste, Datenbank erst beim ersten Aufruf und nur lesend geöffnet.</summary>
    private AccountTools CreateTools(FakeHelloVault? hello = null)
    {
        var provider = NewProvider();
        var access = new DatabaseAccess(
            hello ?? new FakeHelloVault(),
            provider.GetRequiredService<IReadOnlyDatabaseSession>(),
            provider.GetRequiredService<DatabaseOptions>(),
            new ListLogger<DatabaseAccess>());
        return new AccountTools(access, new AccountService(provider.GetRequiredService<IUnitOfWorkFactory>()));
    }

    [Fact]
    public async Task ListAccounts_ReturnsActiveAccountsWithBalanceAndBank()
    {
        var result = await CreateTools().ListAccounts();

        Assert.Equal(["Girokonto", "Riester", "Tagesgeld"], result.Select(a => a.Name).Order());
        var giro = result.Single(a => a.Name == "Girokonto");
        Assert.Equal(1000m, giro.Balance);
        Assert.Equal("Checking", giro.Type);
        Assert.Equal("EUR", giro.Currency);
        Assert.False(string.IsNullOrEmpty(giro.Bank));
        Assert.False(giro.IsArchived);
    }

    [Fact]
    public async Task ListAccounts_IncludesArchivedOnRequest()
    {
        var result = await CreateTools().ListAccounts(includeArchived: true);

        Assert.Contains(result, a => a.Name == "Altes Konto" && a.IsArchived);
    }

    [Fact]
    public async Task ListAccounts_InterestRateIsInPercent()
    {
        var result = await CreateTools().ListAccounts();

        Assert.Equal(3.5m, result.Single(a => a.Name == "Tagesgeld").InterestRatePercent);
    }

    /// <summary>Bis zur Maskierung (Plan-Schritt 6) verlassen weder IBAN noch Notizen den Rechner.</summary>
    [Fact]
    public async Task ListAccounts_LeaksNeitherIbanNorNotes()
    {
        var json = JsonSerializer.Serialize(await CreateTools().ListAccounts(includeArchived: true));

        Assert.DoesNotContain("DE89", json);
        Assert.DoesNotContain(PrivateNote, json);
        Assert.DoesNotContain("iban", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1234567", json);
        Assert.DoesNotContain("contract", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ListAccounts_MarksPensionContracts_WithPensionStart()
    {
        var result = await CreateTools().ListAccounts();

        var riester = result.Single(a => a.Name == "Riester");
        Assert.True(riester.IsPension);
        Assert.Equal("Riester", riester.Type);
        Assert.Equal(new DateOnly(2055, 3, 1), riester.MaturityDate);
        Assert.Null(riester.Bank);
        Assert.False(result.Single(a => a.Name == "Tagesgeld").IsPension);
    }

    [Fact]
    public async Task ListAccounts_WhenHelloIsCancelled_FailsWithMessage_AndWorksAfterwards()
    {
        var hello = new FakeHelloVault().Returns(new HelloUnlockResult(HelloUnlockStatus.Cancelled));
        var tools = CreateTools(hello);

        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => tools.ListAccounts());

        Assert.NotEmpty(await tools.ListAccounts());
    }
}
