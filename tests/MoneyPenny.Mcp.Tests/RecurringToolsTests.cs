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

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Namen, IBANs und Nummern sind erfunden.</summary>
public sealed class RecurringToolsTests : IAsyncLifetime
{
    private const string PersonIban = "DE89370400440532013000";
    private static readonly DateOnly Today = new(2026, 11, 23);

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var accounts = new AccountService(factory);
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var opening = new DateOnly(2025, 1, 1);
        var giro = await accounts.SaveAsync(new AccountDraft(null, "Girokonto", bankId, AccountType.Checking, null, "EUR", 0m, opening, null, null, null, null));
        var savings = await accounts.SaveAsync(new AccountDraft(null, "Tagesgeld", bankId, AccountType.Savings, null, "EUR", 0m, opening, null, null, null, null));

        var hierarchy = await new CategoryService(factory).GetHierarchyAsync();
        var strom = hierarchy.All.Single(c => hierarchy.PathOf(c.Id) == "Wohnen › Strom").Id;
        var service = new TransactionService(factory);

        // Vier Monatszahlungen am Monatsersten: August bis November 2026.
        async Task Monthly(int account, decimal amount, string counterparty, string purpose, int? category,
            Func<int, string?> bookingText, string? iban = null)
        {
            for (var month = 8; month <= 11; month++)
            {
                await service.SaveAsync(new TransactionDraft(null, account, new DateOnly(2026, month, 1), null, amount, counterparty,
                    iban, purpose, bookingText(month), null, [new SplitLine(amount, category)], [], ApplyRules: false));
            }
        }

        await Monthly(giro, -89.90m, "Stadtwerke Musterstadt GmbH", "Abschlag Kd 123456", strom, _ => "Lastschrift");
        await Monthly(giro, -750m, "Max Mustermann", "Miete Max Mustermann", null, _ => "Dauerauftrag", PersonIban);
        await Monthly(giro, -12.99m, "Netflix", "Abo", null, _ => "Kartenzahlung");
        await Monthly(giro, 3200m, "Musterfirma AG", "Gehalt", null, _ => "Gutschrift");
        // Ohne Rechtsform; nur eine der vier Buchungen ist eine Lastschrift – das genügt, um als Firma zu gelten.
        await Monthly(giro, -30m, "Fitness Mueller", "Beitrag", null, month => month == 10 ? "Lastschrift" : "Überweisung");
        await Monthly(savings, 5m, "Musterbank AG", "Zinsen", null, _ => "Gutschrift");
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private RecurringTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new RecurringTools(
            access,
            services.GetRequiredService<RecurringPaymentService>(),
            services.GetRequiredService<AccountService>(),
            services.GetRequiredService<TransactionService>(),
            new TransactionMasker(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry()),
            new FixedTimeProvider(Today));
    }

    [Fact]
    public async Task DetectsTheMonthlyPayments_WithAmountsDatesAndCategory()
    {
        var result = await CreateTools().RecurringPayments();

        var stadtwerke = Assert.Single(result.Payments, p => p.Counterparty == "Stadtwerke Musterstadt GmbH");
        Assert.Equal("Monthly", stadtwerke.Interval);
        Assert.Equal(-89.90m, stadtwerke.Amount);
        Assert.Equal(-89.90m, stadtwerke.MonthlyAmount);
        Assert.Equal(4, stadtwerke.Occurrences);
        Assert.Equal(new DateOnly(2026, 11, 1), stadtwerke.LastDate);
        Assert.Equal(new DateOnly(2026, 12, 1), stadtwerke.NextDate);
        Assert.Equal("Wohnen › Strom", stadtwerke.Category);
        Assert.Equal("Girokonto", stadtwerke.Account);
    }

    [Fact]
    public async Task Person_IsPseudonymized()
    {
        var result = await CreateTools().RecurringPayments();

        var rent = Assert.Single(result.Payments, p => p.Amount == -750m);
        Assert.StartsWith("Gegenseite #", rent.Counterparty);
    }

    [Theory]
    [InlineData("Netflix", "Kartenzahlung")]
    [InlineData("Fitness Mueller", "Lastschrift bei einer von vier Buchungen")]
    public async Task CompanyWithoutLegalForm_IsRecognizedByItsBookingTexts(string name, string reason)
    {
        var result = await CreateTools().RecurringPayments();

        Assert.True(result.Payments.Any(p => p.Counterparty == name), $"{name} sollte sichtbar sein ({reason}).");
    }

    [Fact]
    public async Task MonthlyTotals_SumAllPayments_AcrossAccounts()
    {
        var result = await CreateTools().RecurringPayments();

        Assert.Equal(6, result.Count);
        Assert.False(result.Truncated);
        Assert.Equal(3200m + 5m, result.MonthlyIncome);
        Assert.Equal(-89.90m - 750m - 12.99m - 30m, result.MonthlyExpenses);
    }

    [Fact]
    public async Task Payments_AreSortedByTheLargestMonthlyAmount()
    {
        var amounts = (await CreateTools().RecurringPayments()).Payments.Select(p => Math.Abs(p.MonthlyAmount)).ToList();

        Assert.Equal(amounts.OrderByDescending(a => a), amounts);
    }

    [Fact]
    public async Task AccountFilter_RestrictsTheResult()
    {
        var result = await CreateTools().RecurringPayments(account: "tagesgeld");

        var only = Assert.Single(result.Payments);
        Assert.Equal("Musterbank AG", only.Counterparty);
        Assert.Equal(5m, result.MonthlyIncome);
        await Assert.ThrowsAsync<McpException>(() => CreateTools().RecurringPayments(account: "Sparbuch"));
    }

    [Fact]
    public async Task ShortLookback_FindsLessHistory_AndTheRangeIsReported()
    {
        var result = await CreateTools().RecurringPayments(lookbackYears: 1);

        Assert.Equal(Today.AddYears(-1), result.From);
        Assert.Equal(Today, result.AsOf);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-1)]
    public async Task LookbackOutsideTheAllowedRange_IsRejected(int years) =>
        await Assert.ThrowsAsync<McpException>(() => CreateTools().RecurringPayments(lookbackYears: years));

    [Fact]
    public async Task SerializedResult_ContainsNoRawPersonalData()
    {
        var json = JsonSerializer.Serialize(await CreateTools().RecurringPayments());

        Assert.DoesNotContain("Mustermann", json);
        Assert.DoesNotContain(PersonIban, json);
        Assert.DoesNotContain("123456", json);
    }

    [Fact]
    public async Task WhenHelloIsCancelled_FailsWithMessage() =>
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => CreateTools(
            new FakeHelloVault().Returns(new Platform.Security.HelloUnlockResult(Platform.Security.HelloUnlockStatus.Cancelled)))
            .RecurringPayments());
}
