using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class DepotFlowBuilderTests
{
    private const int Etf = 7, Aktie = 8;
    private static readonly DateOnly February = new(2026, 2, 1), EndOfFebruary = new(2026, 2, 28);
    private static readonly DepotFlowDepot Depot1 = new(1, "Depot"), Depot2 = new(2, "Zweitdepot");

    private int _id;

    private SecurityTransaction Tx(SecurityTransactionType type, string date, int? security = Etf, decimal quantity = 0, decimal price = 0,
        decimal amount = 0, decimal fees = 0, decimal taxes = 0, int depot = 1, int? savingsPlan = null) => new()
    {
        Id = ++_id, DepotId = depot, SecurityId = security, Type = type, Date = DateOnly.Parse(date), Quantity = quantity, Price = price,
        Amount = amount, Fees = fees, Taxes = taxes, SavingsPlanId = savingsPlan,
    };

    private static PriceHistory Prices(params (int Security, string Date, decimal Price)[] prices) =>
        new(prices.Select(p => new SecurityPrice { SecurityId = p.Security, Date = DateOnly.Parse(p.Date), Price = p.Price }));

    private static decimal Band(DepotFlowGraph graph, string source, string target) =>
        graph.Links.Single(l => l.SourceId == source && l.TargetId == target).Value;

    [Fact]
    public void Example_FromThePlan_SplitsTheChangeIntoGrossFlows()
    {
        // Vor Februar 100 Stück à 100 €; im Februar Sparplan 5 Stück (1,50 € Gebühr), Verkauf 20 Stück (5 € Gebühr, 50 € Steuer),
        // Dividende 100 € (25 € Steuer), Depotgebühr 10 €; Ende Februar 85 Stück à 110 € = 9.350 €.
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2026-01-10", quantity: 100, price: 100),
            Tx(SecurityTransactionType.Buy, "2026-02-02", quantity: 5, price: 100, fees: 1.5m, savingsPlan: 1),
            Tx(SecurityTransactionType.Sell, "2026-02-10", quantity: 20, price: 100, fees: 5, taxes: 50),
            Tx(SecurityTransactionType.Dividend, "2026-02-15", amount: 100, taxes: 25),
            Tx(SecurityTransactionType.Fee, "2026-02-20", security: null, amount: 10),
        };

        var graph = DepotFlowBuilder.Build([Depot1], transactions, Prices((Etf, "2026-01-31", 100), (Etf, "2026-02-27", 110)), February, EndOfFebruary);

        var depot = DepotFlowBuilder.DepotId(1);
        Assert.Equal((10_000m, 501.5m, 100m, 10m, 850m),
            (Band(graph, "start", depot), Band(graph, "sparplan", depot), Band(graph, "dividende", depot), Band(graph, "kosten", depot),
                Band(graph, "kursgewinn", depot)));
        Assert.Equal((16.5m, 75m, 1945m, 75m, 9350m),
            (Band(graph, depot, "gebuehren"), Band(graph, depot, "steuern"), Band(graph, depot, "verkauf"), Band(graph, depot, "ausgezahlt"),
                Band(graph, depot, "end")));
        var check = Assert.Single(graph.Checks);
        Assert.Equal((11_461.5m, 0m), (check.Inflow, check.Difference));
        Assert.Equal(["start", "sparplan", "dividende", "kosten", "kursgewinn", depot, "gebuehren", "steuern", "verkauf", "ausgezahlt", "end"],
            graph.Nodes.Select(n => n.Id));
        Assert.Equal([0, 0, 0, 0, 0, 1, 2, 2, 2, 2, 2], graph.Nodes.Select(n => n.Column));
        Assert.Empty(graph.Hints);
    }

    [Fact]
    public void TwoDepots_ShareTheOuterNodes_LossesAndDeliveriesAreShown_AndPositionsWithoutPriceGiveAHint()
    {
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2026-01-10", quantity: 10, price: 100, fees: 1),
            Tx(SecurityTransactionType.Buy, "2026-02-05", quantity: 10, price: 100),
            Tx(SecurityTransactionType.AdvanceLumpSum, "2026-02-06", amount: 20, taxes: 3),
            Tx(SecurityTransactionType.DeliveryIn, "2026-02-03", security: Aktie, quantity: 10, price: 50, depot: 2),
        };

        var graph = DepotFlowBuilder.Build([Depot1, Depot2], transactions, Prices((Etf, "2026-01-31", 100), (Etf, "2026-02-27", 90)),
            February, EndOfFebruary);

        var (depot1, depot2) = (DepotFlowBuilder.DepotId(1), DepotFlowBuilder.DepotId(2));
        Assert.Equal((1000m, 1000m, 3m), (Band(graph, "start", depot1), Band(graph, "kauf", depot1), Band(graph, "kosten", depot1)));
        Assert.Equal((200m, 3m, 1800m), (Band(graph, depot1, "kursverlust"), Band(graph, depot1, "steuern"), Band(graph, depot1, "end")));
        Assert.Equal((500m, 500m), (Band(graph, "einlieferung", depot2), Band(graph, depot2, "end")));   // ohne Kurs: Einstand
        Assert.DoesNotContain(graph.Links, l => l.TargetId == depot2 && l.SourceId == "kursgewinn");
        Assert.All(graph.Checks, c => Assert.Equal(0m, c.Difference));
        Assert.Equal(["Eine Position ist ohne Kurs bis zum Ende des Zeitraums – bewertet mit dem Einstand; Kaufnebenkosten erscheinen dann als Kursgewinn."],
            graph.Hints);
    }

    [Fact]
    public void DepotWithoutValueOrMovements_IsLeftOut()
    {
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2026-01-10", quantity: 10, price: 100),
            Tx(SecurityTransactionType.Sell, "2026-01-20", quantity: 10, price: 110),
        };

        var graph = DepotFlowBuilder.Build([Depot1], transactions, Prices(), February, EndOfFebruary);

        Assert.Empty(graph.Nodes);
        Assert.Empty(graph.Checks);
    }

    [Fact]
    public void Levels_SplitTheEndValueByGroupAndPosition_SharedAcrossDepots()
    {
        const int Goldbarren = 9, Silbermuenze = 10;
        var securities = new Dictionary<int, DepotFlowSecurity>
        {
            [Etf] = new(Etf, "MSCI World", "ETFs"), [Aktie] = new(Aktie, "Siemens", "Aktien"),
            [Goldbarren] = new(Goldbarren, "Goldbarren 100 g", "Gold"), [Silbermuenze] = new(Silbermuenze, "Maple Leaf", "Silber"),
        };
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2026-01-10", quantity: 10, price: 100),
            Tx(SecurityTransactionType.Buy, "2026-01-10", security: Aktie, quantity: 2, price: 150),
            Tx(SecurityTransactionType.Buy, "2026-01-10", quantity: 5, price: 100, depot: 2),
            Tx(SecurityTransactionType.Buy, "2026-01-10", security: Goldbarren, quantity: 1, price: 9000, depot: 2),
            Tx(SecurityTransactionType.Buy, "2026-01-10", security: Silbermuenze, quantity: 10, price: 30, depot: 2),
        };
        var prices = Prices((Etf, "2026-02-27", 110), (Aktie, "2026-02-27", 150), (Goldbarren, "2026-02-27", 9500), (Silbermuenze, "2026-02-27", 32));

        DepotFlowGraph Graph(int levels) =>
            DepotFlowBuilder.Build([Depot1, Depot2], transactions, prices, February, EndOfFebruary, securities, levels);

        var one = Graph(1);
        var two = Graph(2);
        var three = Graph(3);

        Assert.Contains(one.Nodes, n => n.Id == "end");
        Assert.DoesNotContain(two.Nodes, n => n.Id == "end");
        Assert.Equal(["gruppe:Gold", "gruppe:ETFs", "gruppe:Silber", "gruppe:Aktien"], two.Nodes.Where(n => n.Column == 2 && n.Id.StartsWith("gruppe:")).Select(n => n.Id));
        Assert.Equal((1100m, 550m), (Band(two, DepotFlowBuilder.DepotId(1), "gruppe:ETFs"), Band(two, DepotFlowBuilder.DepotId(2), "gruppe:ETFs")));
        Assert.DoesNotContain(two.Nodes, n => n.Column == 3);
        Assert.Equal(1650m, Band(three, "gruppe:ETFs", $"position:{Etf}"));
        Assert.Equal(("Maple Leaf", 3, true), (three.Nodes.Single(n => n.Id == $"position:{Silbermuenze}").Label,
            three.Nodes.Single(n => n.Id == $"position:{Silbermuenze}").Column, three.Nodes.Single(n => n.Id == $"position:{Silbermuenze}").CanMerge));
        Assert.Equal([$"position:{Goldbarren}", $"position:{Etf}", $"position:{Silbermuenze}", $"position:{Aktie}"],
            three.Nodes.Where(n => n.Column == 3).Select(n => n.Id));
        Assert.All(new[] { one, two, three }.SelectMany(g => g.Checks), c => Assert.Equal(0m, c.Difference));
        Assert.Equal(one.Links.Where(l => l.TargetId == "end").Sum(l => l.Value), two.Links.Where(l => l.TargetId.StartsWith("gruppe:")).Sum(l => l.Value));
        _ = SankeyLayout.Arrange(three.Nodes, three.Links);
    }
}
