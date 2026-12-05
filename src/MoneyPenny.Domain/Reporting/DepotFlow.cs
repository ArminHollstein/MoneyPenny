using System.Globalization;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Ein Depot im Depot-Sankey.</summary>
public sealed record DepotFlowDepot(int Id, string Name);

/// <summary>Wertpapier für die Aufteilung des Depotwerts am Ende: Name und Gruppe (z. B. „ETFs“, „Gold“).</summary>
public sealed record DepotFlowSecurity(int Id, string Name, string Group);

/// <summary>Kontrolle je Depot: Zufluss = Abfluss, wenn das Rechenmodell aufgeht.</summary>
public sealed record DepotFlowCheck(int DepotId, decimal Inflow, decimal Outflow)
{
    public decimal Difference => Inflow - Outflow;
}

/// <summary>Knoten und Bänder für das Depot-Sankey, die Kontrolle je Depot und Hinweise (z. B. Positionen ohne Kurs).</summary>
public sealed record DepotFlowGraph(IReadOnlyList<SankeyNode> Nodes, IReadOnlyList<SankeyLink> Links, IReadOnlyList<DepotFlowCheck> Checks,
    IReadOnlyList<string> Hints);

/// <summary>
/// Wie sich der Depotwert in einem Zeitraum zusammensetzt – brutto gerechnet, damit Gebühren und Steuern eigene Bänder sind.
/// Links fließen Depotwert am Anfang, Käufe (Sparplan und einzeln, samt Nebenkosten), Einlieferungen, Dividenden (brutto),
/// vom Verrechnungskonto bezahlte Gebühren und Steuern und ein Kursgewinn in jedes Depot; rechts fließen Gebühren, Steuern,
/// Verkaufserlöse (netto), Auslieferungen, ausgezahlte Dividenden (netto), ein Kursverlust und der Depotwert am Ende ab.
/// Die Kursänderung ist die Ausgleichsgröße: Ende − Anfang − (Kurswert der Käufe und Einlieferungen − Kurswert der Verkäufe
/// und Auslieferungen). Positionen ohne Kurs zählen wie auf der Depotseite mit ihrem Einstand.
/// Ab Stufe 2 teilt sich der Depotwert am Ende nach Wertpapiergruppe auf, ab Stufe 3 dahinter nach Position.
/// </summary>
public static class DepotFlowBuilder
{
    public const int DepotColumn = 1;

    /// <summary>Stufen: 1 = Depotwert am Ende, 2 = je Wertpapiergruppe, 3 = je Position.</summary>
    public const int MaxLevels = 3;

    public const string GroupPrefix = "gruppe:";
    public const string PositionPrefix = "position:";

    private const string GainColor = "#22C55E";
    private const string LossColor = "#F43F5E";
    private const string CostColor = "#F59E0B";
    private const string ValueColor = "#94A3B8";

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Feste Knoten in der Reihenfolge, in der sie je Spalte stehen.</summary>
    private static readonly Side[] Sides =
    [
        Side.Start, Side.SavingsPlan, Side.Buys, Side.DeliveriesIn, Side.Dividends, Side.CostsFromAccount, Side.FeeRefunds,
        Side.TaxRefunds, Side.Gain,
        Side.Fees, Side.Taxes, Side.Sales, Side.DeliveriesOut, Side.DividendsPaid, Side.RefundsToAccount, Side.Loss, Side.End,
    ];

    /// <param name="transactions">Alle Vorgänge der Depots, auch vor dem Zeitraum – für den Bestand am Anfang.</param>
    /// <param name="securities">Name und Gruppe je Wertpapier; nur für Stufe 2 und 3 nötig.</param>
    /// <param name="levels">1 … <see cref="MaxLevels"/>, siehe dort.</param>
    public static DepotFlowGraph Build(IReadOnlyList<DepotFlowDepot> depots, IReadOnlyCollection<SecurityTransaction> transactions,
        PriceHistory prices, DateOnly from, DateOnly to, IReadOnlyDictionary<int, DepotFlowSecurity>? securities = null, int levels = 1)
    {
        var links = new Dictionary<(string Source, string Target), decimal>();
        var breakdown = new EndValueBreakdown(securities ?? new Dictionary<int, DepotFlowSecurity>(), Math.Clamp(levels, 1, MaxLevels));
        var depotNodes = new List<SankeyNode>();
        var checks = new List<DepotFlowCheck>();
        var before = from.AddDays(-1);

        foreach (var depot in depots)
        {
            var own = transactions.Where(t => t.DepotId == depot.Id).ToList();
            var start = DepotHistory.ValueAt(own, prices, before).MarketValue;
            var end = DepotHistory.ValueAt(own, prices, to).MarketValue;
            var sums = DepotFlowSums.Of(own.Where(t => t.Date > before && t.Date <= to));
            if (start == 0 && end == 0 && sums.IsEmpty)
            {
                continue;
            }

            var node = DepotId(depot.Id);
            depotNodes.Add(new SankeyNode(node, depot.Name, DepotColumn, ValueColor));
            void Flow(decimal amount, Side incoming, Side outgoing)
            {
                if (amount > 0)
                {
                    links[(incoming.Id, node)] = links.GetValueOrDefault((incoming.Id, node)) + amount;
                }
                else if (amount < 0)
                {
                    links[(node, outgoing.Id)] = links.GetValueOrDefault((node, outgoing.Id)) - amount;
                }
            }

            Flow(start, Side.Start, Side.End);
            Flow(sums.SavingsPlanBuys, Side.SavingsPlan, Side.Sales);
            Flow(sums.OtherBuys, Side.Buys, Side.Sales);
            Flow(sums.DeliveriesIn, Side.DeliveriesIn, Side.DeliveriesOut);
            Flow(sums.DividendsGross, Side.Dividends, Side.DividendsPaid);
            Flow(sums.CostsFromAccount, Side.CostsFromAccount, Side.RefundsToAccount);
            Flow(-sums.Fees, Side.FeeRefunds, Side.Fees);
            Flow(-sums.Taxes, Side.TaxRefunds, Side.Taxes);
            Flow(-sums.Sales, Side.Buys, Side.Sales);
            Flow(-sums.DeliveriesOut, Side.DeliveriesIn, Side.DeliveriesOut);
            Flow(-sums.DividendsPaid, Side.Dividends, Side.DividendsPaid);
            Flow(end - start - sums.NetVolume, Side.Gain, Side.Loss);
            if (breakdown.Levels == 1)
            {
                Flow(-end, Side.Start, Side.End);
            }
            else
            {
                breakdown.Add(node, own, prices, to, links);
            }

            checks.Add(new DepotFlowCheck(depot.Id, links.Where(l => l.Key.Target == node).Sum(l => l.Value),
                links.Where(l => l.Key.Source == node).Sum(l => l.Value)));
        }

        var used = links.Keys.SelectMany(k => new[] { k.Source, k.Target }).ToHashSet();
        var sideNodes = Sides.Where(s => used.Contains(s.Id)).Select(s => new SankeyNode(s.Id, s.Label, s.Column, s.Color)).ToList();
        var nodes = sideNodes.Where(n => n.Column == 0).Concat(depotNodes).Concat(sideNodes.Where(n => n.Column > DepotColumn))
            .Concat(breakdown.Nodes(links)).ToList();
        return new DepotFlowGraph(nodes, links.Select(l => new SankeyLink(l.Key.Source, l.Key.Target, l.Value)).ToList(), checks,
            Hints(depots, transactions, prices, to));
    }

    public static string DepotId(int depotId) => $"depot:{depotId}";

    /// <summary>Offene Positionen ohne Kurs bis zum Ende des Zeitraums – ihr Wert ist nur der Einstand.</summary>
    private static List<string> Hints(IReadOnlyList<DepotFlowDepot> depots, IReadOnlyCollection<SecurityTransaction> transactions,
        PriceHistory prices, DateOnly to)
    {
        var withoutPrice = depots
            .SelectMany(d => PortfolioCalculator.Calculate(transactions.Where(t => t.DepotId == d.Id), to).Values)
            .Count(p => p.IsOpen && prices.PriceAt(p.SecurityId, to) is null);
        return withoutPrice == 0 ? [] :
        [
            string.Format(German, "{0} ohne Kurs bis zum Ende des Zeitraums – bewertet mit dem Einstand; Kaufnebenkosten erscheinen dann als Kursgewinn.",
                withoutPrice == 1 ? "Eine Position ist" : $"{withoutPrice} Positionen sind"),
        ];
    }

    /// <summary>
    /// Teilt den Depotwert am Ende nach Wertpapiergruppe (Spalte 2) und Position (Spalte 3) auf. Gruppen und Positionen mehrerer
    /// Depots fallen zusammen; je Spalte nach Wert absteigend, Positionen in der Reihenfolge ihrer Gruppe.
    /// </summary>
    private sealed class EndValueBreakdown(IReadOnlyDictionary<int, DepotFlowSecurity> securities, int levels)
    {
        private readonly Dictionary<string, SankeyNode> _nodes = [];

        public int Levels => levels;

        public void Add(string depotNode, IReadOnlyCollection<SecurityTransaction> transactions, PriceHistory prices, DateOnly to,
            Dictionary<(string Source, string Target), decimal> links)
        {
            foreach (var position in PortfolioCalculator.Calculate(transactions, to).Values.Where(p => p.IsOpen))
            {
                var value = DepotHistory.MarketValue(position, prices, to);
                var security = securities.GetValueOrDefault(position.SecurityId)
                               ?? new DepotFlowSecurity(position.SecurityId, "Wertpapier", "Wertpapiere");
                var group = Node(GroupPrefix + security.Group, security.Group, 2);
                AddLink(links, depotNode, group, value);
                if (levels >= 3)
                {
                    AddLink(links, group, Node(PositionPrefix + security.Id, security.Name, 3), value);
                }
            }
        }

        public IEnumerable<SankeyNode> Nodes(Dictionary<(string Source, string Target), decimal> links)
        {
            var values = _nodes.Keys.ToDictionary(id => id, id => links.Where(l => l.Key.Target == id).Sum(l => l.Value));
            var visible = _nodes.Values.Where(n => values[n.Id] > 0).ToList();
            var groups = visible.Where(n => n.Column == 2).OrderByDescending(n => values[n.Id]).ToList();
            var groupRank = groups.Select((n, i) => (n.Id, i)).ToDictionary(x => x.Id, x => x.i);
            var groupOf = links.Keys.Where(k => k.Target.StartsWith(PositionPrefix, StringComparison.Ordinal))
                .GroupBy(k => k.Target)
                .ToDictionary(g => g.Key, g => g.First().Source);
            var positions = visible.Where(n => n.Column == 3)
                .OrderBy(n => groupRank[groupOf[n.Id]]).ThenByDescending(n => values[n.Id]);
            return groups.Concat(positions);
        }

        private string Node(string id, string label, int column)
        {
            _nodes.TryAdd(id, new SankeyNode(id, label, column, ValueColor, CanMerge: true));
            return id;
        }

        private static void AddLink(Dictionary<(string Source, string Target), decimal> links, string source, string target, decimal value)
        {
            if (value > 0)
            {
                links[(source, target)] = links.GetValueOrDefault((source, target)) + value;
            }
        }
    }

    /// <summary>Fester Knoten links (Spalte 0) oder rechts (Spalte 2).</summary>
    private sealed record Side(string Id, string Label, int Column, string? Color = null)
    {
        public static readonly Side Start = new("start", "Depotwert am Anfang", 0, ValueColor);
        public static readonly Side SavingsPlan = new("sparplan", "Sparplan", 0, GainColor);
        public static readonly Side Buys = new("kauf", "Käufe", 0, GainColor);
        public static readonly Side DeliveriesIn = new("einlieferung", "Einlieferungen", 0);
        public static readonly Side Dividends = new("dividende", "Dividenden (brutto)", 0, GainColor);
        public static readonly Side CostsFromAccount = new("kosten", "Gebühren und Steuern vom Konto", 0, CostColor);
        public static readonly Side FeeRefunds = new("gebuehrenerstattung", "Gebührenerstattung", 0);
        public static readonly Side TaxRefunds = new("steuererstattung", "Steuererstattung", 0);
        public static readonly Side Gain = new("kursgewinn", "Kursgewinn", 0, GainColor);
        public static readonly Side Fees = new("gebuehren", "Gebühren", 2, CostColor);
        public static readonly Side Taxes = new("steuern", "Steuern", 2, CostColor);
        public static readonly Side Sales = new("verkauf", "Verkaufserlöse", 2);
        public static readonly Side DeliveriesOut = new("auslieferung", "Auslieferungen", 2);
        public static readonly Side DividendsPaid = new("ausgezahlt", "Dividenden ausgezahlt", 2);
        public static readonly Side RefundsToAccount = new("erstattung", "Erstattungen aufs Konto", 2);
        public static readonly Side Loss = new("kursverlust", "Kursverlust", 2, LossColor);
        public static readonly Side End = new("end", "Depotwert am Ende", 2, ValueColor);
    }
}

/// <summary>Summen der Vorgänge eines Depots im Zeitraum, aufgeteilt wie die Bänder des Depot-Sankeys.</summary>
internal sealed record DepotFlowSums(
    decimal SavingsPlanBuys,
    decimal OtherBuys,
    decimal DeliveriesIn,
    decimal DividendsGross,
    decimal CostsFromAccount,
    decimal Fees,
    decimal Taxes,
    decimal Sales,
    decimal DeliveriesOut,
    decimal DividendsPaid,
    decimal NetVolume,
    bool IsEmpty)
{
    /// <summary>
    /// Käufe und Einlieferungen zählen mit Nebenkosten (so geht das Geld vom Konto ab), Verkäufe netto (so kommt es an);
    /// <see cref="NetVolume"/> ist der reine Kurswert, um den sich der Bestand dadurch ändert.
    /// </summary>
    public static DepotFlowSums Of(IEnumerable<SecurityTransaction> transactions)
    {
        decimal savingsPlan = 0, buys = 0, deliveriesIn = 0, dividends = 0, costs = 0, fees = 0, taxes = 0, sales = 0,
            deliveriesOut = 0, paid = 0, volume = 0;
        var any = false;
        foreach (var t in transactions)
        {
            any = true;
            switch (t.Type)
            {
                case SecurityTransactionType.Buy when t.SavingsPlanId is not null:
                    savingsPlan += t.Volume + t.Fees + t.Taxes;
                    (fees, taxes, volume) = (fees + t.Fees, taxes + t.Taxes, volume + t.Volume);
                    break;
                case SecurityTransactionType.Buy:
                    buys += t.Volume + t.Fees + t.Taxes;
                    (fees, taxes, volume) = (fees + t.Fees, taxes + t.Taxes, volume + t.Volume);
                    break;
                case SecurityTransactionType.DeliveryIn:
                    deliveriesIn += t.Volume + t.Fees + t.Taxes;
                    (fees, taxes, volume) = (fees + t.Fees, taxes + t.Taxes, volume + t.Volume);
                    break;
                case SecurityTransactionType.Sell:
                    sales += t.Volume - t.Fees - t.Taxes;
                    (fees, taxes, volume) = (fees + t.Fees, taxes + t.Taxes, volume - t.Volume);
                    break;
                case SecurityTransactionType.DeliveryOut:
                    deliveriesOut += t.Volume;
                    volume -= t.Volume;
                    break;
                case SecurityTransactionType.Dividend:
                    (dividends, paid, taxes) = (dividends + t.Amount, paid + t.Amount - t.Taxes, taxes + t.Taxes);
                    break;
                case SecurityTransactionType.Fee:
                    (costs, fees) = (costs + t.Amount, fees + t.Amount);
                    break;
                case SecurityTransactionType.Tax:
                    (costs, taxes) = (costs + t.Amount, taxes + t.Amount);
                    break;
                case SecurityTransactionType.AdvanceLumpSum:
                    (costs, taxes) = (costs + t.Taxes, taxes + t.Taxes);
                    break;
            }
        }
        return new DepotFlowSums(savingsPlan, buys, deliveriesIn, dividends, costs, fees, taxes, sales, deliveriesOut, paid, volume, !any);
    }
}
