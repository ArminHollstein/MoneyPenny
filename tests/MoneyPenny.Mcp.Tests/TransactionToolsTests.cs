using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Namen, IBANs und Nummern sind erfunden.</summary>
public sealed class TransactionToolsTests : IAsyncLifetime
{
    private const string PersonIban = "DE89370400440532013000";
    private const string SecretNote = "Geheime Notiz zur Scheidung";
    private static readonly DateOnly Today = new(2026, 11, 23);

    private McpTestDatabase _database = null!;
    private int _giroId;
    private int _savingsId;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var accounts = new AccountService(factory);
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        _giroId = await accounts.SaveAsync(new AccountDraft(null, "Girokonto", bankId, AccountType.Checking, null, "EUR", 1000m, new DateOnly(2025, 1, 1), null, null, null, null));
        _savingsId = await accounts.SaveAsync(new AccountDraft(null, "Tagesgeld", bankId, AccountType.Savings, null, "EUR", 0m, new DateOnly(2025, 1, 1), null, null, null, null));

        var hierarchy = await new CategoryService(factory).GetHierarchyAsync();
        int Category(string path) => hierarchy.All.Single(c => hierarchy.PathOf(c.Id) == path).Id;
        var strom = Category("Wohnen › Strom");
        var miete = Category("Wohnen › Miete");
        var gehalt = Category("Gehalt");

        var service = new TransactionService(factory);
        async Task Book(int account, DateOnly date, decimal amount, string counterparty, string purpose, int? category,
            string? bookingText = "Überweisung", string? iban = null, string? notes = null) =>
            await service.SaveAsync(new TransactionDraft(null, account, date, null, amount, counterparty, iban, purpose, bookingText,
                notes, [new SplitLine(amount, category)], [], ApplyRules: false));

        await Book(_giroId, new DateOnly(2026, 11, 20), -89.90m, "Stadtwerke Musterstadt GmbH", "Abschlag Kd 123456", strom, "Lastschrift");
        await Book(_giroId, new DateOnly(2026, 11, 1), -750m, "Max Mustermann", "Miete November Max Mustermann", miete,
            iban: PersonIban, notes: SecretNote);
        await Book(_giroId, new DateOnly(2026, 10, 1), -750m, "Max Mustermann", "Miete Oktober", miete, iban: PersonIban);
        await Book(_giroId, new DateOnly(2026, 10, 28), 3200m, "Musterfirma AG", "Gehalt Oktober", gehalt);
        await Book(_giroId, new DateOnly(2026, 11, 10), -25m, "Erika Musterfrau", "Kino", null);
        await Book(_savingsId, new DateOnly(2026, 11, 5), 5m, "Musterbank AG", "Zinsen", null);
        await Book(_giroId, new DateOnly(2026, 6, 1), -80m, "Stadtwerke Musterstadt GmbH", "Abschlag Juni", strom, "Lastschrift");
        await service.SaveTransferAsync(new TransferDraft(null, _giroId, _savingsId, new DateOnly(2026, 11, 15), 500m, "Sparen"));
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private TransactionTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new TransactionTools(
            access,
            services.GetRequiredService<TransactionService>(),
            services.GetRequiredService<AccountService>(),
            services.GetRequiredService<CategoryService>(),
            new TransactionMasker(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry()),
            new FixedTimeProvider(Today));
    }

    private static Task<TransactionSearchResult> Search(TransactionTools tools, string? text = null, string? account = null,
        string? category = null, string? type = null, int limit = TransactionTools.DefaultLimit, DateOnly? from = null, DateOnly? to = null,
        decimal? minAmount = null, bool onlyUncategorized = false) =>
        tools.SearchTransactions(from, to, account, category, type, minAmount, null, text, onlyUncategorized, limit);

    /// <summary>Wie im Server: Die Vertragsnummer kommt beim Aufruf aus der Datenbank, nicht aus dem Test.</summary>
    [Fact]
    public async Task PensionContribution_HidesTheContractNumber_AndValuationIsFoundByType()
    {
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var riester = await new AccountService(factory).SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null,
            "EUR", 8000m, new DateOnly(2025, 1, 1), null, null, null, null, "RV-2019-4471"));
        await new TransactionService(factory).SaveTransferAsync(
            new TransferDraft(null, _giroId, riester, new DateOnly(2026, 11, 1), 100m, "Riester-Beitrag Vertrag RV-2019-4471"));
        await new PensionService(factory).RecordStatementAsync(riester, new DateOnly(2026, 11, 2), 8300m);

        var (access, services, contracts) = _database.CreateMaskedAccess();
        var tools = new TransactionTools(access, services.GetRequiredService<TransactionService>(),
            services.GetRequiredService<AccountService>(), services.GetRequiredService<CategoryService>(),
            new TransactionMasker(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry(), contracts), new FixedTimeProvider(Today));

        var json = JsonSerializer.Serialize(await Search(tools, account: "Riester"));
        var valuation = Assert.Single((await Search(tools, type: "valuation")).Transactions);

        Assert.DoesNotContain("4471", json);
        Assert.Contains(KnownContractNumbers.Placeholder, json);
        Assert.Equal((200m, nameof(TransactionKind.Valuation)), (valuation.Amount, valuation.Kind));
    }

    [Fact]
    public async Task PendingFilter_SeparatesPendingFromBookedTransactions()
    {
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var pendingId = await new TransactionService(factory).SaveAsync(new TransactionDraft(null, _giroId, new DateOnly(2026, 11, 22), null,
            -12.50m, "Musterbäckerei", null, "Frühstück", null, null, [new SplitLine(-12.50m, null)], [], ApplyRules: false, IsPending: true));
        var tools = CreateTools();

        var pending = await tools.SearchTransactions(null, null, null, null, null, null, null, null, false, TransactionTools.DefaultLimit, pending: true);
        var booked = await tools.SearchTransactions(null, null, null, null, null, null, null, null, false, TransactionTools.DefaultLimit, pending: false);
        var all = await Search(tools);

        var only = Assert.Single(pending.Transactions);
        Assert.Equal((pendingId, true), (only.Id, only.IsPending));
        Assert.All(booked.Transactions, t => Assert.False(t.IsPending));
        Assert.Equal(all.Count, booked.Count + 1);
    }

    [Fact]
    public async Task WithoutDates_SearchesTheLast90Days_NewestFirst()
    {
        var result = await Search(CreateTools());

        Assert.Equal(Today.AddDays(-90), result.From);
        Assert.Equal(Today, result.To);
        Assert.DoesNotContain(result.Transactions, t => t.Purpose == "Abschlag Juni");
        Assert.Equal(result.Transactions.OrderByDescending(t => t.Date).Select(t => t.Id), result.Transactions.Select(t => t.Id));
    }

    [Fact]
    public async Task ExplicitRange_IncludesOlderBookings()
    {
        var result = await Search(CreateTools(), from: new DateOnly(2026, 1, 1), to: new DateOnly(2026, 12, 31));

        Assert.Contains(result.Transactions, t => t.Purpose == "Abschlag Juni");
    }

    [Fact]
    public async Task FromAfterTo_IsRejected() =>
        await Assert.ThrowsAsync<McpException>(() => Search(CreateTools(), from: new DateOnly(2026, 12, 1), to: new DateOnly(2026, 1, 1)));

    [Fact]
    public async Task Persons_ArePseudonymized_InCounterpartyAndPurpose_AndKeepTheirNumber()
    {
        var result = await Search(CreateTools(), category: "Wohnen › Miete");

        Assert.Equal(2, result.Count);
        Assert.All(result.Transactions, t => Assert.StartsWith("Gegenseite #", t.Counterparty));
        Assert.Single(result.Transactions.Select(t => t.Counterparty).Distinct());
        Assert.All(result.Transactions, t => Assert.DoesNotContain("Mustermann", t.Purpose));
        Assert.All(result.Transactions, t => Assert.Equal("DE89 **** **** **** **30 00", t.CounterpartyIban));
    }

    [Fact]
    public async Task Companies_KeepTheirName_AndLongNumbersAreMasked()
    {
        var stadtwerke = Assert.Single((await Search(CreateTools(), text: "stadtwerke")).Transactions);

        Assert.Equal("Stadtwerke Musterstadt GmbH", stadtwerke.Counterparty);
        Assert.Equal("Abschlag Kd ******", stadtwerke.Purpose);
    }

    /// <summary>Der Kern: Was die Maskierung ausschließen soll, steht nirgends im Ergebnis – auch nicht als Notiz.</summary>
    [Fact]
    public async Task SerializedResult_ContainsNoRawPersonalData()
    {
        var json = JsonSerializer.Serialize(await Search(CreateTools(), from: new DateOnly(2026, 1, 1), to: Today));

        Assert.DoesNotContain("Mustermann", json);
        Assert.DoesNotContain("Musterfrau", json);
        Assert.DoesNotContain(SecretNote, json);
        Assert.DoesNotContain("Geheime", json);
        Assert.DoesNotContain(PersonIban, json);
        Assert.DoesNotContain("123456", json);
    }

    [Theory]
    [InlineData("Mustermann")]
    [InlineData("Max")]
    [InlineData("Musterfrau")]
    [InlineData("Scheidung")]
    public async Task TextSearchForHiddenValues_FindsNothing(string text) =>
        Assert.Equal(0, (await Search(CreateTools(), text: text, from: new DateOnly(2026, 1, 1), to: Today)).Count);

    [Fact]
    public async Task TextSearch_FindsThePseudonymThatIsVisible()
    {
        var tools = CreateTools();
        var person = (await Search(tools, category: "Wohnen › Miete")).Transactions[0].Counterparty;

        var result = await Search(tools, text: person);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task Totals_CoverAllMatches_EvenWhenTheListIsTruncated_AndIgnoreTransfers()
    {
        var all = await Search(CreateTools());
        var truncated = await Search(CreateTools(), limit: 2);

        Assert.True(truncated.Truncated);
        Assert.Equal(2, truncated.Returned);
        Assert.Equal(all.Count, truncated.Count);
        Assert.Equal(all.TotalInflow, truncated.TotalInflow);
        Assert.Equal(all.TotalOutflow, truncated.TotalOutflow);
        Assert.Equal(3200m + 5m, all.TotalInflow);
        Assert.Equal(-89.90m - 750m - 750m - 25m, all.TotalOutflow);
        Assert.Contains(all.Transactions, t => t.Kind == "Transfer");
    }

    [Fact]
    public async Task Limit_IsCappedAt200_AndMustBePositive()
    {
        var result = await Search(CreateTools(), limit: 10_000);

        Assert.False(result.Truncated);
        await Assert.ThrowsAsync<McpException>(() => Search(CreateTools(), limit: 0));
    }

    [Fact]
    public async Task AccountFilter_UsesTheName()
    {
        var result = await Search(CreateTools(), account: "tagesgeld");

        Assert.All(result.Transactions, t => Assert.Equal("Tagesgeld", t.Account));
        Assert.NotEmpty(result.Transactions);
        await Assert.ThrowsAsync<McpException>(() => Search(CreateTools(), account: "Sparbuch"));
    }

    [Fact]
    public async Task CategoryFilter_IncludesSubcategories()
    {
        var result = await Search(CreateTools(), category: "Wohnen");

        Assert.Equal(3, result.Count);
    }

    [Theory]
    [InlineData("income", 2)]
    [InlineData("EXPENSE", 4)]
    [InlineData("transfer", 2)]
    public async Task TypeFilter(string type, int expected) =>
        Assert.Equal(expected, (await Search(CreateTools(), type: type)).Count);

    [Fact]
    public async Task UnknownType_IsRejected() =>
        await Assert.ThrowsAsync<McpException>(() => Search(CreateTools(), type: "spende"));

    [Fact]
    public async Task AmountAndUncategorizedFilters()
    {
        Assert.Equal(1, (await Search(CreateTools(), minAmount: 1000m)).Count);
        Assert.Equal(2, (await Search(CreateTools(), onlyUncategorized: true)).Count);
    }

    [Fact]
    public async Task WhenHelloIsCancelled_FailsWithMessage() =>
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => Search(CreateTools(
            new FakeHelloVault().Returns(new Platform.Security.HelloUnlockResult(Platform.Security.HelloUnlockStatus.Cancelled)))));
}
