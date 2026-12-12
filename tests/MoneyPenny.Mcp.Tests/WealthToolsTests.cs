using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Werte sind erfunden.</summary>
public sealed class WealthToolsTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 11, 23);

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var accounts = new AccountService(factory);
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var opening = new DateOnly(2016, 1, 1);
        Task<int> Account(string name, AccountType type, decimal start) => accounts.SaveAsync(
            new AccountDraft(null, name, bankId, type, null, "EUR", start, opening, null, null, null, null));
        var giro = await Account("Girokonto", AccountType.Checking, 1000m);
        await Account("Tagesgeld", AccountType.Savings, 5000m);
        await Account("Kredit", AccountType.Loan, -2000m);

        var service = new TransactionService(factory);
        Task Book(DateOnly date, decimal amount) => service.SaveAsync(new TransactionDraft(
            null, giro, date, null, amount, "Gegenseite", null, "Zweck", null, null, [new SplitLine(amount, null)], [], ApplyRules: false));
        await Book(new DateOnly(2026, 1, 15), 500m);
        await Book(new DateOnly(2026, 6, 15), -200m);
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private WealthTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new WealthTools(
            access, services.GetRequiredService<WealthReportService>(), services.GetRequiredService<AccountService>(), new FixedTimeProvider(Today));
    }

    [Fact]
    public async Task WithoutDates_CoversTwelveMonths_UpToToday()
    {
        var result = await CreateTools().WealthReport();

        Assert.Equal(new DateOnly(2025, 12, 1), result.From);
        Assert.Equal(Today, result.To);
        Assert.Equal(12, result.History.Count);
        Assert.Equal(Today, result.History[^1].Date);
    }

    [Fact]
    public async Task ItemsShowStartEndAndChange_PerAccount()
    {
        var result = await CreateTools().WealthReport();

        var giro = result.Items.Single(i => i.Name == "Girokonto");
        Assert.Equal(new WealthItem("Girokonto", "Checking", false, 1000m, 1300m, 300m), giro);
        Assert.Equal(new WealthItem("Tagesgeld", "Savings", false, 5000m, 5000m, 0m), result.Items.Single(i => i.Name == "Tagesgeld"));
    }

    [Fact]
    public async Task NetWorth_IsTheSumOfAllItems_AndTheChangeIsConsistent()
    {
        var result = await CreateTools().WealthReport();

        Assert.Equal(result.Items.Sum(i => i.Start), result.StartNetWorth);
        Assert.Equal(result.Items.Sum(i => i.End), result.EndNetWorth);
        Assert.Equal(result.EndNetWorth - result.StartNetWorth, result.Change);
        Assert.Equal(result.EndNetWorth, result.History[^1].NetWorth);
        Assert.Equal(300m, result.Change);
    }

    [Fact]
    public async Task PensionContracts_CountInNetWorth_AndAreSummedSeparately()
    {
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        await new AccountService(factory).SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null, "EUR", 8000m,
            new DateOnly(2016, 1, 1), null, new DateOnly(2055, 1, 1), null, null, "RV-1234567"));

        var result = await CreateTools().WealthReport();

        var riester = result.Items.Single(i => i.Name == "Riester");
        Assert.True(riester.IsPension);
        Assert.Equal("Riester", riester.Type);
        Assert.Equal(8000m, result.PensionValue);
        Assert.Equal(1300m + 5000m - 2000m + 8000m, result.EndNetWorth);
        Assert.False(result.Items.Single(i => i.Name == "Tagesgeld").IsPension);
    }

    [Fact]
    public async Task LoanReducesTheNetWorth()
    {
        var result = await CreateTools().WealthReport();

        var loan = result.Items.Single(i => i.Name == "Kredit");
        Assert.Equal(-2000m, loan.End);
        Assert.Equal(1300m + 5000m - 2000m, result.EndNetWorth);
    }

    [Fact]
    public async Task ChangePercent_RelatesToTheStartValue()
    {
        var result = await CreateTools().WealthReport();

        Assert.Equal(Math.Round(300m / result.StartNetWorth * 100, 1), result.ChangePercent);
    }

    [Fact]
    public async Task LongPeriods_AreThinnedToAtMost36Points_KeepingFirstAndLast()
    {
        var result = await CreateTools().WealthReport(new DateOnly(2017, 1, 1), Today);

        Assert.Equal(WealthOverview.MaxHistoryPoints, result.History.Count);
        Assert.Equal(Today, result.History[^1].Date);
        Assert.Equal(result.History.OrderBy(p => p.Date).Select(p => p.Date), result.History.Select(p => p.Date));
        Assert.Equal(result.History.Count, result.History.Select(p => p.Date).Distinct().Count());
    }

    [Fact]
    public async Task AccountFilter_RestrictsTheItems()
    {
        var result = await CreateTools().WealthReport(account: "tagesgeld");

        Assert.Equal("Tagesgeld", Assert.Single(result.Items).Name);
        Assert.Equal(5000m, result.EndNetWorth);
    }

    [Fact]
    public async Task WithoutSecurities_NoAssetClassesAreListed() =>
        Assert.Empty((await CreateTools().WealthReport()).SecuritiesByAssetClass);

    [Fact]
    public async Task InvalidArguments_AreRejected()
    {
        await Assert.ThrowsAsync<McpException>(() => CreateTools().WealthReport(to: Today.AddDays(1)));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().WealthReport(Today, Today.AddDays(-1)));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().WealthReport(account: "Sparbuch"));
    }

    [Fact]
    public async Task WhenHelloIsCancelled_FailsWithMessage() =>
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => CreateTools(
            new FakeHelloVault().Returns(new Platform.Security.HelloUnlockResult(Platform.Security.HelloUnlockStatus.Cancelled)))
            .WealthReport());
}
