using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Namen und Nummern sind erfunden.</summary>
public sealed class CashflowToolsTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 11, 23);
    private readonly TransactionMasker _masker = new(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry());

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var accounts = new AccountService(factory);
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var opening = new DateOnly(2024, 1, 1);
        Task<int> Account(string name) => accounts.SaveAsync(
            new AccountDraft(null, name, bankId, AccountType.Checking, null, "EUR", 0m, opening, null, null, null, null));
        var giro = await Account("Girokonto");
        var second = await Account("Zweitkonto");

        var hierarchy = await new CategoryService(factory).GetHierarchyAsync();
        int Category(string path) => hierarchy.All.Single(c => hierarchy.PathOf(c.Id) == path).Id;
        var service = new TransactionService(factory);
        Task Book(int account, DateOnly date, decimal amount, string counterparty, string category, string bookingText) =>
            service.SaveAsync(new TransactionDraft(null, account, date, null, amount, counterparty, null, "Kd 123456", bookingText,
                null, [new SplitLine(amount, Category(category))], [], ApplyRules: false));

        await Book(giro, new DateOnly(2026, 11, 2), -750m, "Max Mustermann", "Wohnen › Miete", "Dauerauftrag");
        await Book(giro, new DateOnly(2026, 10, 2), -750m, "Max Mustermann", "Wohnen › Miete", "Dauerauftrag");
        await Book(giro, new DateOnly(2026, 10, 5), -90m, "Stadtwerke Musterstadt GmbH", "Wohnen › Strom", "Lastschrift");
        await Book(giro, new DateOnly(2026, 10, 20), 20m, "Stadtwerke Musterstadt GmbH", "Wohnen › Strom", "Gutschrift");
        await Book(giro, new DateOnly(2026, 10, 28), 3000m, "Musterfirma AG", "Gehalt", "Gutschrift");
        await Book(second, new DateOnly(2026, 11, 3), -40m, "Erika Musterfrau", "Freizeit › Urlaub", "Überweisung");
        await Book(giro, new DateOnly(2025, 10, 2), -700m, "Max Mustermann", "Wohnen › Miete", "Dauerauftrag");
        await service.SaveTransferAsync(new TransferDraft(null, giro, second, new DateOnly(2026, 11, 10), 500m, "Sparen"));
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private CashflowTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new CashflowTools(
            access,
            services.GetRequiredService<CashflowReportService>(),
            services.GetRequiredService<TransactionService>(),
            services.GetRequiredService<AccountService>(),
            services.GetRequiredService<CategoryService>(),
            _masker,
            new FixedTimeProvider(Today));
    }

    [Fact]
    public async Task PensionContributionAndValuation_ChangeNeitherIncomeNorExpenses()
    {
        var before = (await CreateTools().CashflowReport()).Total;
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var giro = (await new AccountService(factory).GetAllAsync(includeArchived: false)).Single(a => a.Name == "Girokonto").Id;
        var riester = await new AccountService(factory).SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null,
            "EUR", 8000m, new DateOnly(2024, 1, 1), null, null, null, null, "RV-2019-4471"));
        await new TransactionService(factory).SaveTransferAsync(
            new TransferDraft(null, giro, riester, new DateOnly(2026, 11, 1), 100m, "Riester-Beitrag Vertrag RV-2019-4471"));
        await new PensionService(factory).RecordStatementAsync(riester, new DateOnly(2026, 11, 2), 8450m);

        var after = (await CreateTools().CashflowReport()).Total;

        Assert.Equal(before, after);
    }

    [Fact]
    public async Task WithoutDates_CoversTwelveCalendarMonths_WithTotals()
    {
        var result = await CreateTools().CashflowReport();

        Assert.Equal(new DateOnly(2025, 12, 1), result.From);
        Assert.Equal(Today, result.To);
        Assert.Equal(12, result.Months.Count);
        Assert.Equal(new CashflowTotals(3000m, 1610m, 1390m), result.Total);
        Assert.Equal(1570m, result.FixedExpenses);
        Assert.Equal(40m, result.VariableExpenses);
        Assert.Equal(new CashflowMonth("2026-10", 3000m, 820m, 820m, 0m), result.Months.Single(m => m.Month == "2026-10"));
        Assert.Null(result.PreviousYear);
    }

    [Fact]
    public async Task PreviousYear_IsReported_WhenBookingsReachBackFarEnough()
    {
        var result = await CreateTools().CashflowReport(new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 31));

        Assert.Equal(700m, result.PreviousYear!.Expenses);
        Assert.Equal(700m, result.ExpenseCategories.Single(c => c.Name == "Wohnen").PreviousYearAmount);
    }

    [Fact]
    public async Task Categories_AreTopLevel_AndCanBeExpanded()
    {
        var top = await CreateTools().CashflowReport();
        var housing = await CreateTools().CashflowReport(category: "Wohnen");

        Assert.Equal(["Wohnen", "Freizeit"], top.ExpenseCategories.Select(c => c.Name));
        Assert.Equal(["Gehalt"], top.IncomeCategories.Select(c => c.Name));
        Assert.Equal([("Miete", 1500m), ("Strom", 70m)], housing.ExpenseCategories.Select(c => (c.Name, c.Amount)));
        Assert.Equal(top.Total, housing.Total);
    }

    [Fact]
    public async Task TopCounterparties_AreMasked_NetOfRefunds_AndWithoutTransfers()
    {
        var result = await CreateTools().CashflowReport();

        Assert.Equal([1500m, 70m, 40m], result.TopPayees.Select(p => p.Amount));
        Assert.StartsWith("Gegenseite #", result.TopPayees[0].Counterparty);
        Assert.Equal(2, result.TopPayees[0].Count);
        Assert.Equal("Stadtwerke Musterstadt GmbH", result.TopPayees[1].Counterparty);
        Assert.Equal([new CounterpartyAmount("Musterfirma AG", 3000m, 1)], result.TopPayers);
    }

    [Fact]
    public async Task Pseudonyms_AreSharedWithTheMaskerOfOtherTools()
    {
        var expected = _masker.MaskName("Max Mustermann", "Dauerauftrag").Text;

        Assert.Equal(expected, (await CreateTools().CashflowReport()).TopPayees[0].Counterparty);
    }

    [Fact]
    public async Task AccountFilter_AppliesToTotalsAndCounterparties()
    {
        var result = await CreateTools().CashflowReport(account: "Zweitkonto");

        Assert.Equal(40m, result.Total.Expenses);
        Assert.Equal(40m, Assert.Single(result.TopPayees).Amount);
        Assert.Empty(result.TopPayers);
    }

    [Fact]
    public async Task SerializedResult_ContainsNoRawPersonalData()
    {
        var json = JsonSerializer.Serialize(await CreateTools().CashflowReport());

        Assert.DoesNotContain("Mustermann", json);
        Assert.DoesNotContain("Musterfrau", json);
        Assert.DoesNotContain("123456", json);
    }

    [Fact]
    public async Task InvalidArguments_AreRejected()
    {
        await Assert.ThrowsAsync<McpException>(() => CreateTools().CashflowReport(Today, Today.AddDays(-1)));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().CashflowReport(new DateOnly(2000, 1, 1), Today));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().CashflowReport(account: "Sparbuch"));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().CashflowReport(category: "Raumfahrt"));
    }

    [Fact]
    public async Task WhenHelloIsCancelled_FailsWithMessage() =>
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => CreateTools(
            new FakeHelloVault().Returns(new Platform.Security.HelloUnlockResult(Platform.Security.HelloUnlockStatus.Cancelled)))
            .CashflowReport());
}
