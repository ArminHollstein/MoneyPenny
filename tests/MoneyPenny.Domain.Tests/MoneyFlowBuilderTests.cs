using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class MoneyFlowBuilderTests
{
    private static readonly DateOnly Day = new(2026, 11, 5);

    private static readonly CategoryClassifier Classifier = new(new CategoryHierarchy(
    [
        new Category { Id = 1, Name = "Gehalt", Direction = CategoryDirection.Income },
        new Category { Id = 10, Name = "Lebensmittel", Direction = CategoryDirection.Expense },
        new Category { Id = 11, Name = "Supermarkt", ParentId = 10, Direction = CategoryDirection.Expense },
        new Category { Id = 12, Name = "Bäcker", ParentId = 11, Direction = CategoryDirection.Expense },
        new Category { Id = 20, Name = "Wohnen", Direction = CategoryDirection.Expense },
    ]));

    private static readonly Dictionary<int, string> Names = new() { [1] = "Giro", [2] = "Tagesgeld", [3] = "Alt" };

    private static ReportEntry Entry(int account, decimal amount, int? category) => new(0, account, Day, amount, category, "Gegenseite");

    private static ExcludedBooking Transfer(int account, decimal amount, int? partner, TransactionKind kind = TransactionKind.Transfer) =>
        new(0, account, Day, amount, kind, partner, false);

    private static decimal Band(MoneyFlowGraph graph, string source, string target) =>
        graph.Links.Single(l => l.SourceId == source && l.TargetId == target).Value;

    private static SankeyNode Node(MoneyFlowGraph graph, string id) => graph.Nodes.Single(n => n.Id == id);

    [Fact]
    public void StartAndIncome_FlowThroughTheAccount_IntoCategoriesTransfersAndEndBalance()
    {
        // Giro: 1.000 + 3.000 Gehalt − 900 Miete − 200 Lebensmittel (davon 50 Bäcker) − 500 aufs Tagesgeld = 2.400.
        var graph = MoneyFlowBuilder.Build(
            [new(1, "Giro", "#123456", 1000m, 2400m), new(2, "Tagesgeld", null, 0m, 500m)],
            [Entry(1, 3000m, 1), Entry(1, -900m, 20), Entry(1, -150m, 11), Entry(1, -50m, 12)],
            [Transfer(1, -500m, 2), Transfer(2, 500m, 1)],
            Classifier, Names, onlyMovements: false);

        var giro = MoneyFlowBuilder.AccountId(1);
        var tagesgeld = MoneyFlowBuilder.AccountId(2);
        Assert.Equal(1000m, Band(graph, MoneyFlowBuilder.StartId, giro));
        Assert.Equal(3000m, Band(graph, "ein:1", giro));
        Assert.Equal((900m, 200m), (Band(graph, giro, "aus:20"), Band(graph, giro, "aus:10")));
        Assert.Equal((200m, 50m), (Band(graph, "aus:10", "aus:11"), Band(graph, "aus:11", "aus:12")));
        Assert.Equal((500m, 500m), (Band(graph, giro, "ab:Transfer:2"), Band(graph, "zu:Transfer:1", tagesgeld)));
        Assert.Equal((2400m, 500m), (Band(graph, giro, MoneyFlowBuilder.EndId), Band(graph, tagesgeld, MoneyFlowBuilder.EndId)));

        Assert.Equal(("→ Tagesgeld", 2), (Node(graph, "ab:Transfer:2").Label, Node(graph, "ab:Transfer:2").Column));
        Assert.Equal(("← Giro", 0), (Node(graph, "zu:Transfer:1").Label, Node(graph, "zu:Transfer:1").Column));
        Assert.Equal([2, 3, 4], new[] { "aus:10", "aus:11", "aus:12" }.Select(id => Node(graph, id).Column));
        Assert.Equal(("#123456", false), (Node(graph, giro).Color, Node(graph, giro).CanMerge));
        Assert.True(Node(graph, "aus:11").CanMerge);
        Assert.All(graph.Checks, c => Assert.Equal(0m, c.Difference));
        Assert.Empty(graph.Hints);
    }

    [Fact]
    public void Columns_StartWithBalanceAndEndWithEndBalance_SubcategoriesFollowTheirParents()
    {
        var categories = new CategoryHierarchy(
        [
            new Category { Id = 1, Name = "Groß", Direction = CategoryDirection.Expense },
            new Category { Id = 2, Name = "Klein", Direction = CategoryDirection.Expense },
            new Category { Id = 3, Name = "Unter Groß", ParentId = 1, Direction = CategoryDirection.Expense },
            new Category { Id = 4, Name = "Unter Klein", ParentId = 2, Direction = CategoryDirection.Expense },
        ]);
        var graph = MoneyFlowBuilder.Build([new(1, "Giro", null, 100m, 1m)],
            // „Groß“ (100) vor „Klein“ (50); darunter „Unter Groß“ (10) vor „Unter Klein“ (50) – Reihenfolge der Eltern, nicht des Betrags.
            [Entry(1, 1000m, null), Entry(1, -10m, 3), Entry(1, -90m, 1), Entry(1, -50m, 4)],
            [Transfer(1, -900m, null)],
            new CategoryClassifier(categories), Names, onlyMovements: false);

        var column2 = graph.Nodes.Where(n => n.Column == 2).Select(n => n.Id).ToList();
        Assert.Equal(["aus:1", "aus:2", "ab:Transfer:-", MoneyFlowBuilder.EndId], column2);
        Assert.Equal(["aus:3", "aus:4"], graph.Nodes.Where(n => n.Column == 3).Select(n => n.Id));
        Assert.Equal([MoneyFlowBuilder.StartId, "ein:-"], graph.Nodes.Where(n => n.Column == 0).Select(n => n.Id));
        Assert.Equal(("Einnahmen ohne Kategorie", "→ Umbuchung"), (Node(graph, "ein:-").Label, Node(graph, "ab:Transfer:-").Label));
    }

    [Fact]
    public void MaxCategoryLevels_CutsTheExpenseTree_AndKeepsTheAmountsInTheParent()
    {
        var accounts = new List<MoneyFlowAccount> { new(1, "Giro", null, 0m, 0m) };
        var entries = new[] { Entry(1, 1000m, 1), Entry(1, -500m, 20), Entry(1, -300m, 11), Entry(1, -200m, 12) };

        var all = MoneyFlowBuilder.Build(accounts, entries, [], Classifier, Names, onlyMovements: true);
        var two = MoneyFlowBuilder.Build(accounts, entries, [], Classifier, Names, onlyMovements: true, maxCategoryLevels: 2);
        var one = MoneyFlowBuilder.Build(accounts, entries, [], Classifier, Names, onlyMovements: true, maxCategoryLevels: 1);

        Assert.Equal([3, 3, 3], new[] { all, two, one }.Select(g => g.CategoryLevels));
        Assert.Contains(all.Nodes, n => n.Id == "aus:12");
        Assert.DoesNotContain(two.Nodes, n => n.Id == "aus:12");
        Assert.Equal(500m, Band(two, "aus:10", "aus:11"));
        Assert.DoesNotContain(one.Nodes, n => n.Id is "aus:11" or "aus:12");
        Assert.Equal(500m, Band(one, MoneyFlowBuilder.AccountId(1), "aus:10"));
        Assert.All(one.Checks, c => Assert.Equal(0m, c.Difference));
    }

    [Fact]
    public void CategoryLevels_IsZero_WithoutCategorizedExpenses()
    {
        var graph = MoneyFlowBuilder.Build([new(1, "Giro", null, 0m, 0m)], [Entry(1, 100m, 1), Entry(1, -100m, null)], [],
            Classifier, Names, onlyMovements: true);

        Assert.Equal(0, graph.CategoryLevels);
    }

    private static ReportEntry Paid(decimal amount, int? category, string counterparty) => new(0, 1, Day, amount, category, counterparty);

    private static MoneyFlowGraph WithCounterparties(IReadOnlyList<ReportEntry> entries, int? maxCategoryLevels = null) =>
        MoneyFlowBuilder.Build([new(1, "Giro", null, 0m, 0m)], entries, [], Classifier, Names, onlyMovements: true, maxCategoryLevels,
            includeCounterparties: true);

    [Fact]
    public void Counterparties_FollowTheirCategory_SpellingsAreMergedAndRefundsNetted()
    {
        var graph = WithCounterparties(
        [
            Paid(1060m, 1, "Arbeitgeber"), Paid(-900m, 20, "Vermieter"),
            Paid(-100m, 11, "REWE Markt"), Paid(-50m, 11, " rewe  markt"), Paid(20m, 11, "REWE Markt"), Paid(-30m, 11, "Aldi"),
        ]);

        Assert.Equal(900m, Band(graph, "aus:20", "gs:aus:20:VERMIETER"));
        Assert.Equal((130m, 30m), (Band(graph, "aus:11", "gs:aus:11:REWE MARKT"), Band(graph, "aus:11", "gs:aus:11:ALDI")));
        var rewe = Node(graph, "gs:aus:11:REWE MARKT");
        Assert.Equal(("REWE Markt", 4, Node(graph, "aus:11").Color, true), (rewe.Label, rewe.Column, rewe.Color, rewe.CanMerge));
        Assert.Equal(3, Node(graph, "gs:aus:20:VERMIETER").Column);
        Assert.DoesNotContain(graph.Nodes, n => n.Id.StartsWith("gs:aus:10:", StringComparison.Ordinal));   // alles fließt an Supermarkt weiter
        Assert.DoesNotContain(graph.Nodes, n => n.Id.StartsWith(MoneyFlowBuilder.OtherCounterpartiesPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain(graph.Nodes, n => n.Id.StartsWith("gs:ein", StringComparison.Ordinal));
        Assert.All(graph.Checks, c => Assert.Equal(0m, c.Difference));
    }

    [Fact]
    public void Counterparties_BeyondTheLimit_AreCollectedUnderMore_WhichComesLast()
    {
        var amounts = new[] { 70m, 60m, 50m, 40m, 30m, 20m, 10m };
        var graph = WithCounterparties([.. amounts.Select((a, i) => Paid(-a, 20, $"Händler {i + 1}"))]);

        var more = Node(graph, "gw:aus:20");
        Assert.Equal(("Weitere", 30m), (more.Label, Band(graph, "aus:20", "gw:aus:20")));
        Assert.Equal(["Händler 6", "Händler 7"], more.Members);
        Assert.Equal(MoneyFlowBuilder.CounterpartiesPerCategory, graph.Nodes.Count(n => n.Id.StartsWith("gs:aus:20:", StringComparison.Ordinal)));
        Assert.Equal("gw:aus:20", graph.Nodes.Last(n => n.Column == 3).Id);
    }

    [Fact]
    public void Counterparties_AttachToTheDeepestShownLevel_AndToUncategorized()
    {
        var graph = WithCounterparties([Paid(-100m, 11, "Markt"), Paid(-50m, 12, "Bäckerei"), Paid(-20m, null, "Unbekannt")], maxCategoryLevels: 1);

        Assert.Equal((100m, 50m), (Band(graph, "aus:10", "gs:aus:10:MARKT"), Band(graph, "aus:10", "gs:aus:10:BÄCKEREI")));
        Assert.Equal(20m, Band(graph, "aus:-", "gs:aus:-:UNBEKANNT"));
        Assert.Equal(3, Node(graph, "gs:aus:10:MARKT").Column);
    }

    [Fact]
    public void Counterparties_NeverExceedWhatEndsAtTheCategory()
    {
        // A zahlt 100, B erstattet 30: an Wohnen enden 70 – A passt nicht hinein und steht unter „Weitere“.
        var graph = WithCounterparties([Paid(-100m, 20, "A"), Paid(30m, 20, "B"), Paid(-5m, 20, "")]);

        Assert.Equal(75m, graph.Links.Where(l => l.SourceId == "aus:20").Sum(l => l.Value));
        Assert.Equal(5m, Band(graph, "aus:20", "gs:aus:20:"));
        Assert.Equal(CounterpartyRanking.UnknownName, Node(graph, "gs:aus:20:").Label);
        Assert.Equal(["A"], Node(graph, "gw:aus:20").Members);
    }

    [Fact]
    public void RefundsAreNetted_AndPrevailingRefundsAppearOnTheLeft()
    {
        var graph = MoneyFlowBuilder.Build([new(1, "Giro", null, 0m, 70m)],
            [Entry(1, -100m, 20), Entry(1, 30m, 20), Entry(1, 200m, 11), Entry(1, -60m, 11)],
            [], Classifier, Names, onlyMovements: true);

        Assert.Equal(70m, Band(graph, MoneyFlowBuilder.AccountId(1), "aus:20"));
        Assert.Equal(140m, Band(graph, "ein:11", MoneyFlowBuilder.AccountId(1)));
        Assert.Equal(("Supermarkt", 0), (Node(graph, "ein:11").Label, Node(graph, "ein:11").Column));
    }

    [Fact]
    public void OnlyMovements_LeavesOutBalances_AndNegativeBalancesBecomeAHint()
    {
        var accounts = new List<MoneyFlowAccount> { new(1, "Kreditkarte", null, -100m, -250m) };
        var entries = new[] { Entry(1, -150m, 20) };

        var withBalances = MoneyFlowBuilder.Build(accounts, entries, [], Classifier, Names, onlyMovements: false);
        var movements = MoneyFlowBuilder.Build(accounts, entries, [], Classifier, Names, onlyMovements: true);

        Assert.DoesNotContain(withBalances.Nodes, n => n.Id is MoneyFlowBuilder.StartId or MoneyFlowBuilder.EndId);
        Assert.Equal(["Kreditkarte hat einen negativen Saldo (Anfang -100,00 €, Ende -250,00 €) – dargestellt sind nur die Bewegungen."],
            withBalances.Hints);
        Assert.Empty(movements.Hints);
        Assert.Equal(0m, Assert.Single(movements.Checks).Difference);
    }

    [Fact]
    public void SecurityTrades_AndMissingMovements_AreShown()
    {
        var graph = MoneyFlowBuilder.Build([new(1, "Verrechnungskonto", null, 1000m, 750m)], [],
            [Transfer(1, -400m, null, TransactionKind.SecurityTrade), Transfer(1, 100m, null, TransactionKind.SecurityTrade)],
            Classifier, Names, onlyMovements: false);

        Assert.Equal("→ Wertpapierkauf", Node(graph, "ab:SecurityTrade:-").Label);
        Assert.Equal("← Wertpapierverkauf", Node(graph, "zu:SecurityTrade:-").Label);
        var check = Assert.Single(graph.Checks);
        Assert.Equal((100m, 400m, -50m), (check.Inflow, check.Outflow, check.Difference));
        Assert.Equal(["Verrechnungskonto: Anfangssaldo und Bewegungen ergeben nicht den Endsaldo (Abweichung -50,00 €)."], graph.Hints);
    }
}
