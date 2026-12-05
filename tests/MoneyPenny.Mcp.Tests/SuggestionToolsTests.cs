using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Namen, IBANs und Beträge sind erfunden.</summary>
public sealed class SuggestionToolsTests : IAsyncLifetime
{
    private const string ShopIban = "DE89370400440532013000";

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var giro = await new AccountService(factory).SaveAsync(new AccountDraft(null, "Girokonto", bankId, AccountType.Checking,
            null, "EUR", 0m, new DateOnly(2025, 1, 1), null, null, null, null));

        var hierarchy = await new CategoryService(factory).GetHierarchyAsync();
        var strom = hierarchy.All.Single(c => hierarchy.PathOf(c.Id) == "Wohnen › Strom").Id;
        var wohnen = hierarchy.All.Single(c => hierarchy.PathOf(c.Id) == "Wohnen").Id;
        var service = new TransactionService(factory);

        Task Save(DateOnly date, decimal amount, string counterparty, string? iban, params SplitLine[] splits) =>
            service.SaveAsync(new TransactionDraft(null, giro, date, null, amount, counterparty, iban, "Abschlag", "Lastschrift", null,
                splits, [], ApplyRules: false));

        // Vier gleiche Buchungen an dieselbe IBAN: Ab der dritten gibt es bei MinCount 2 einen Vorschlag.
        for (var month = 1; month <= 4; month++)
        {
            await Save(new DateOnly(2026, month, 1), -89.90m, "Stadtwerke Musterstadt GmbH", ShopIban, new SplitLine(-89.90m, strom));
        }

        // Nicht in der Lernbasis: unkategorisiert, aufgeteilt, Umbuchung.
        await Save(new DateOnly(2026, 5, 1), -89.90m, "Stadtwerke Musterstadt GmbH", ShopIban, new SplitLine(-89.90m, null));
        await Save(new DateOnly(2026, 5, 2), -89.90m, "Stadtwerke Musterstadt GmbH", ShopIban,
            new SplitLine(-50m, strom), new SplitLine(-39.90m, wohnen));
        await using var uow = factory.Create();
        uow.Transactions.Add(Transaction.Create(giro, new DateOnly(2026, 5, 3), -89.90m, "Stadtwerke Musterstadt GmbH", "Abschlag",
            strom, TransactionKind.Transfer));
        await uow.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private SuggestionTools CreateTools()
    {
        var (access, services) = _database.CreateAccess();
        return new SuggestionTools(access, services.GetRequiredService<CategorySuggestionService>());
    }

    [Fact]
    public async Task Evaluate_CountsOnlyTheLearningBase()
    {
        var result = await CreateTools().EvaluateCategorySuggestions(minCounts: [2], minShares: [0.8]);

        Assert.Equal(4, result.Checked);
        Assert.Equal(0, result.WithoutStatement);
        Assert.Equal(365, result.HalfLifeDays);
        var score = Assert.Single(result.Results);
        Assert.Equal((2, 0.8), (score.MinCount, score.MinShare));
        Assert.Equal((2, 2, 0, 2), (score.Suggested, score.Correct, score.Wrong, score.Open));
        Assert.Equal(100.0, score.HitRatePercent);
        Assert.Equal(50.0, score.CoveragePercent);
        Assert.Equal(["Iban", "Counterparty"], score.Stages.Select(s => s.Stage));
        Assert.Equal(2, score.Stages[0].Suggested);
        Assert.Null(score.Stages[1].HitRatePercent);
    }

    [Fact]
    public async Task Evaluate_WithoutParameters_UsesTheDefaultGrid()
    {
        var result = await CreateTools().EvaluateCategorySuggestions();

        Assert.Equal(12, result.Results.Count);
    }

    [Theory]
    [InlineData(new[] { 0 }, null, 365)]
    [InlineData(null, new[] { 1.5 }, 365)]
    [InlineData(new[] { 1, 2, 3, 4, 5, 6, 7 }, null, 365)]
    [InlineData(null, null, 10)]
    public async Task Evaluate_RejectsInvalidParameters(int[]? minCounts, double[]? minShares, int halfLifeDays)
    {
        await Assert.ThrowsAsync<McpException>(() => CreateTools().EvaluateCategorySuggestions(minCounts, minShares, halfLifeDays));
    }

    [Fact]
    public void Overview_CarriesOnlyNumbersAndStageNames()
    {
        static string[] Properties(Type type) => type.GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(["Checked", "HalfLifeDays", "Results", "WithoutStatement"], Properties(typeof(SuggestionEvaluationOverview)));
        Assert.Equal(["Correct", "CoveragePercent", "HitRatePercent", "MinCount", "MinShare", "Open", "Stages", "Suggested", "Wrong"],
            Properties(typeof(SuggestionThresholdScore)));
        Assert.Equal(["Correct", "HitRatePercent", "Stage", "Suggested", "ViaIntermediary", "Wrong"], Properties(typeof(SuggestionStageScore)));
    }
}
