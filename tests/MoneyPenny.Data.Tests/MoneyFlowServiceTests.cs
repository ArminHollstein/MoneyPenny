using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Geldfluss aus echten Buchungen und Salden – erfundene Konten und Beträge.</summary>
public class MoneyFlowServiceTests
{
    private static readonly DateOnly October = new(2026, 10, 1), EndOfOctober = new(2026, 10, 31);

    private static TransactionDraft Booking(int accountId, decimal amount, int categoryId, DateOnly date) =>
        new(null, accountId, date, null, amount, "Gegenseite", null, "Zweck", null, null, [new SplitLine(amount, categoryId)], [], false);

    /// <summary>Girokonto ab August mit Gehalt, Miete und Supermarkt je Monat, im Oktober 500 € aufs Tagesgeld.</summary>
    private static async Task<(int Giro, int Tagesgeld, int Gehalt, int WohnenRoot)> SeedAsync(TestDatabase db)
    {
        var hierarchy = await new CategoryService(db.Factory).GetHierarchyAsync();
        int Id(string name) => hierarchy.All.First(c => c.Name == name).Id;
        var giro = await db.CreateAccountAsync("Girokonto", 1000m, openingDate: new DateOnly(2026, 8, 1));
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 0m, openingDate: new DateOnly(2026, 8, 1));
        await db.CreateAccountAsync("Erst im Dezember", 50m, openingDate: new DateOnly(2026, 12, 1));
        var transactions = new TransactionService(db.Factory);
        foreach (var month in new[] { 8, 9, 10 })
        {
            await transactions.SaveAsync(Booking(giro, 3000m, Id("Gehalt"), new DateOnly(2026, month, 1)));
            await transactions.SaveAsync(Booking(giro, -900m, Id("Miete"), new DateOnly(2026, month, 3)));
            await transactions.SaveAsync(Booking(giro, -300m, Id("Supermarkt"), new DateOnly(2026, month, 12)));
        }
        await transactions.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2026, 10, 20), 500m, "Sparen"));
        return (giro, tagesgeld, Id("Gehalt"), hierarchy.RootOf(Id("Miete")).Id);
    }

    private static decimal Band(MoneyFlowGraph graph, string source, string target) =>
        graph.Links.Single(l => l.SourceId == source && l.TargetId == target).Value;

    [Fact]
    public async Task Flow_StartsWithTheBalanceBeforeThePeriod_AndEndsWithTheBalanceAtItsEnd()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, tagesgeld, gehalt, wohnen) = await SeedAsync(db);

        var graph = await new MoneyFlowService(db.Factory).GetAsync(October, EndOfOctober);

        var giroId = MoneyFlowBuilder.AccountId(giro);
        var tagesgeldId = MoneyFlowBuilder.AccountId(tagesgeld);
        Assert.Equal(4600m, Band(graph, MoneyFlowBuilder.StartId, giroId));            // 1.000 + 2 × (3.000 − 1.200)
        Assert.Equal(3000m, Band(graph, $"ein:{gehalt}", giroId));
        Assert.Equal(900m, Band(graph, giroId, $"aus:{wohnen}"));
        Assert.Equal(500m, Band(graph, giroId, $"ab:Transfer:{tagesgeld}"));
        Assert.Equal(500m, Band(graph, $"zu:Transfer:{giro}", tagesgeldId));
        Assert.Equal((5900m, 500m), (Band(graph, giroId, MoneyFlowBuilder.EndId), Band(graph, tagesgeldId, MoneyFlowBuilder.EndId)));
        Assert.Equal(["Girokonto", "Tagesgeld"], graph.Checks.Select(c => c.Name).Order());
        Assert.All(graph.Checks, c => Assert.Equal(0m, c.Difference));
        Assert.Empty(graph.Hints);
    }

    [Fact]
    public async Task OneAccount_ShowsTheTransferAsLeavingFlow_AndOnlyMovementsDropsTheBalances()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, tagesgeld, _, _) = await SeedAsync(db);
        var service = new MoneyFlowService(db.Factory);

        var onlyGiro = await service.GetAsync(October, EndOfOctober, new HashSet<int> { giro });
        var movements = await service.GetAsync(October, EndOfOctober, onlyMovements: true);

        Assert.DoesNotContain(onlyGiro.Nodes, n => n.Id == MoneyFlowBuilder.AccountId(tagesgeld));
        Assert.Equal("→ Tagesgeld", onlyGiro.Nodes.Single(n => n.Id == $"ab:Transfer:{tagesgeld}").Label);
        Assert.DoesNotContain(movements.Nodes, n => n.Id is MoneyFlowBuilder.StartId or MoneyFlowBuilder.EndId);
        Assert.All(movements.Checks, c => Assert.Equal(0m, c.Difference));
    }

    [Fact]
    public async Task MaxCategoryLevels_ShowsOnlyTheMainCategories_AndKeepsTheFullDepth()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, _, _, wohnen) = await SeedAsync(db);
        var service = new MoneyFlowService(db.Factory);

        var all = await service.GetAsync(October, EndOfOctober);
        var mainOnly = await service.GetAsync(October, EndOfOctober, maxCategoryLevels: 1);

        Assert.True(all.CategoryLevels > 1);
        Assert.Equal(all.CategoryLevels, mainOnly.CategoryLevels);
        Assert.Contains(all.Nodes, n => n.Id.StartsWith("aus:", StringComparison.Ordinal) && n.Column > MoneyFlowBuilder.FirstCategoryColumn);
        Assert.DoesNotContain(mainOnly.Nodes, n => n.Column > MoneyFlowBuilder.FirstCategoryColumn);
        Assert.Equal(900m, Band(mainOnly, MoneyFlowBuilder.AccountId(giro), $"aus:{wohnen}"));
    }

    [Fact]
    public async Task IncludeCounterparties_ShowsWhoReceivedTheMoney()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, _, _, _) = await SeedAsync(db);

        var graph = await new MoneyFlowService(db.Factory).GetAsync(October, EndOfOctober, new HashSet<int> { giro }, includeCounterparties: true);

        var counterparties = graph.Nodes.Where(n => n.Id.StartsWith(MoneyFlowBuilder.CounterpartyPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(["Gegenseite", "Gegenseite"], counterparties.Select(n => n.Label));   // Miete und Supermarkt
        Assert.Equal(1200m, graph.Links.Where(l => counterparties.Any(n => n.Id == l.TargetId)).Sum(l => l.Value));
        Assert.All(graph.Checks, c => Assert.Equal(0m, c.Difference));
    }
}
