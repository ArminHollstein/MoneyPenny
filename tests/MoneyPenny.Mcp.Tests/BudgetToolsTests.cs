using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Werte sind erfunden.</summary>
public sealed class BudgetToolsTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 11, 23);

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var account = await new AccountService(factory).SaveAsync(
            new AccountDraft(null, "Girokonto", bankId, AccountType.Checking, null, "EUR", 0m, new DateOnly(2025, 1, 1), null, null, null, null));

        var hierarchy = await new CategoryService(factory).GetHierarchyAsync();
        int Category(string path) => hierarchy.All.Single(c => hierarchy.PathOf(c.Id) == path).Id;
        var budgets = new BudgetService(factory);
        await budgets.SaveAsync(new BudgetDraft(null, Category("Wohnen"), 1000m, new DateOnly(2026, 1, 1), null));
        await budgets.SaveAsync(new BudgetDraft(null, Category("Freizeit"), 100m, new DateOnly(2026, 1, 1), null));

        var service = new TransactionService(factory);
        Task Book(DateOnly date, decimal amount, string category) =>
            service.SaveAsync(new TransactionDraft(null, account, date, null, amount, "Gegenseite", null, "Zweck", null, null,
                [new SplitLine(amount, Category(category))], [], ApplyRules: false));

        await Book(new DateOnly(2026, 11, 1), -750m, "Wohnen › Miete");
        await Book(new DateOnly(2026, 11, 5), -90m, "Wohnen › Strom");
        await Book(new DateOnly(2026, 11, 12), -120m, "Freizeit › Urlaub");
        await Book(new DateOnly(2026, 10, 12), -60m, "Freizeit › Urlaub");
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private BudgetTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new BudgetTools(access, services.GetRequiredService<BudgetService>(), new FixedTimeProvider(Today));
    }

    [Fact]
    public async Task WithoutDates_ShowsTheCurrentMonth()
    {
        var result = await CreateTools().BudgetStatus();

        Assert.Equal(new DateOnly(2026, 11, 1), result.From);
        Assert.Equal(new DateOnly(2026, 11, 30), result.To);
        Assert.Equal(Today, result.AsOf);
        Assert.Equal(["Freizeit", "Wohnen"], result.Budgets.Select(b => b.Category));
    }

    [Fact]
    public async Task Budgets_ShowPlannedActualRemainingAndPercent_IncludingSubcategories()
    {
        var wohnen = (await CreateTools().BudgetStatus()).Budgets.Single(b => b.Category == "Wohnen");

        Assert.Equal(1000m, wohnen.Planned);
        Assert.Equal(840m, wohnen.Actual);
        Assert.Equal(160m, wohnen.Remaining);
        Assert.Equal(84m, wohnen.UsedPercent);
        Assert.False(wohnen.IsExceeded);
    }

    [Fact]
    public async Task ExceededBudget_HasNegativeRemaining()
    {
        var freizeit = (await CreateTools().BudgetStatus()).Budgets.Single(b => b.Category == "Freizeit");

        Assert.True(freizeit.IsExceeded);
        Assert.Equal(-20m, freizeit.Remaining);
        Assert.Equal(120m, freizeit.UsedPercent);
    }

    [Fact]
    public async Task AheadOfPace_MeansMoreSpentThanDueTodayWithoutBeingExceeded()
    {
        var wohnen = (await CreateTools().BudgetStatus()).Budgets.Single(b => b.Category == "Wohnen");

        Assert.True(wohnen.IsAheadOfPace);
        Assert.InRange(wohnen.PlannedToDate!.Value, 700m, 800m);
    }

    [Fact]
    public async Task Totals_SumAllBudgets()
    {
        var result = await CreateTools().BudgetStatus();

        Assert.Equal(2, result.Count);
        Assert.Equal(1100m, result.TotalPlanned);
        Assert.Equal(960m, result.TotalActual);
    }

    [Fact]
    public async Task SeveralMonths_SumThePlannedAmounts()
    {
        var result = await CreateTools().BudgetStatus(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 30));

        var freizeit = result.Budgets.Single(b => b.Category == "Freizeit");
        Assert.Equal(200m, freizeit.Planned);
        Assert.Equal(180m, freizeit.Actual);
    }

    [Fact]
    public async Task InvalidRange_IsRejected() =>
        await Assert.ThrowsAsync<McpException>(() => CreateTools().BudgetStatus(Today, Today.AddDays(-1)));

    [Fact]
    public async Task WhenHelloIsCancelled_FailsWithMessage() =>
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => CreateTools(
            new FakeHelloVault().Returns(new Platform.Security.HelloUnlockResult(Platform.Security.HelloUnlockStatus.Cancelled)))
            .BudgetStatus());
}
