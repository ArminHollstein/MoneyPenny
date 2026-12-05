using System.Globalization;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Ein Konto im Geldfluss mit seinem Saldo vor Beginn und am Ende des Zeitraums.</summary>
public sealed record MoneyFlowAccount(int Id, string Name, string? Color, decimal StartBalance, decimal EndBalance);

/// <summary>
/// Kontrolle je Konto: Anfangssaldo + Zufluss = Abfluss + Endsaldo. <see cref="Difference"/> ist 0, wenn jede Bewegung im
/// Zeitraum erfasst ist.
/// </summary>
public sealed record MoneyFlowCheck(int AccountId, string Name, decimal Start, decimal Inflow, decimal Outflow, decimal End)
{
    public decimal Difference => Start + Inflow - Outflow - End;
}

/// <summary>Knoten und Bänder für das Sankey-Diagramm, dazu die Kontrolle je Konto und Hinweise (z. B. negative Salden).</summary>
/// <param name="CategoryLevels">Ebenen des Ausgabenbaums ohne Begrenzung (1 = nur Hauptkategorien, 0 = keine Ausgaben nach Kategorie).</param>
public sealed record MoneyFlowGraph(IReadOnlyList<SankeyNode> Nodes, IReadOnlyList<SankeyLink> Links, IReadOnlyList<MoneyFlowCheck> Checks,
    IReadOnlyList<string> Hints, int CategoryLevels);

/// <summary>
/// Baut den Geldfluss eines Zeitraums: links Anfangssaldo, Einnahmen und Zuflüsse aus Umbuchungen, in der Mitte die Konten,
/// rechts die Ausgaben als Kategoriebaum (eine Spalte je Ebene), Abflüsse durch Umbuchungen und der Endbestand. Je Konto
/// gilt Anfangssaldo + Zufluss = Abfluss + Endsaldo. Erstattungen werden je Konto und Kategorie verrechnet; überwiegen sie,
/// steht die Kategorie links als Zufluss. Negative Salden (Kreditkarte, Kredit) erscheinen nicht als Band, nur als Hinweis.
/// </summary>
public static class MoneyFlowBuilder
{
    public const int AccountColumn = 1;
    public const int FirstCategoryColumn = 2;

    /// <summary>So viele Gegenseiten je Kategorie mit eigenem Knoten; der Rest steht unter „Weitere“.</summary>
    public const int CounterpartiesPerCategory = 5;

    /// <summary>So viele Namen nennt der Tooltip von „Weitere“.</summary>
    private const int OtherCounterpartyNames = 10;

    public const string StartId = "start";
    public const string EndId = "end";

    /// <summary>Gegenseite: <c>gs:&lt;Kategorieknoten&gt;:&lt;normalisierter Name&gt;</c>; „Weitere“: <c>gw:&lt;Kategorieknoten&gt;</c>.</summary>
    public const string CounterpartyPrefix = "gs:";
    public const string OtherCounterpartiesPrefix = "gw:";

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <param name="entries">Buchungsteile regulärer Buchungen der Konten im Zeitraum.</param>
    /// <param name="excluded">Umbuchungen und Wertpapierhandel derselben Konten im Zeitraum.</param>
    /// <param name="accountNames">Namen aller Konten, auch außerhalb der Auswahl – für die Gegenseite von Umbuchungen.</param>
    /// <param name="onlyMovements">Anfangs- und Endbestand weglassen.</param>
    /// <param name="maxCategoryLevels">
    /// Höchstens so viele Ebenen des Ausgabenbaums zeigen (1 = nur Hauptkategorien); <c>null</c> = alle. Tiefere Unterkategorien
    /// stecken weiter im Betrag ihrer Elternkategorie.
    /// </param>
    /// <param name="includeCounterparties">
    /// Hinter jeder angezeigten Ausgabenkategorie ihre größten Gegenseiten (höchstens <see cref="CounterpartiesPerCategory"/>),
    /// der Rest als „Weitere“.
    /// </param>
    public static MoneyFlowGraph Build(IReadOnlyList<MoneyFlowAccount> accounts, IReadOnlyList<ReportEntry> entries,
        IReadOnlyList<ExcludedBooking> excluded, CategoryClassifier classifier, IReadOnlyDictionary<int, string> accountNames,
        bool onlyMovements, int? maxCategoryLevels = null, bool includeCounterparties = false)
    {
        var graph = new GraphBuilder(classifier.Hierarchy);
        var inAccounts = accounts.Select(a => a.Id).ToHashSet();
        foreach (var account in accounts)
        {
            graph.Node(AccountId(account.Id), account.Name, AccountColumn, account.Color);
        }

        var expenses = AddCategories(graph, entries.Where(e => inAccounts.Contains(e.AccountId)), classifier);
        var categoryLevels = AddExpenseTree(graph, expenses, maxCategoryLevels);
        if (includeCounterparties)
        {
            AddCounterparties(graph, expenses, maxCategoryLevels);
        }
        AddExcluded(graph, excluded.Where(e => inAccounts.Contains(e.AccountId)), accountNames);
        var hints = onlyMovements ? new List<string>() : AddBalances(graph, accounts);
        var checks = accounts.Select(a => graph.Check(a)).ToList();
        hints.AddRange(checks.Where(c => c.Difference != 0).Select(c => string.Format(German,
            "{0}: Anfangssaldo und Bewegungen ergeben nicht den Endsaldo (Abweichung {1:N2} €).", c.Name, c.Difference)));
        return new MoneyFlowGraph(graph.OrderedNodes(), graph.Links, checks, hints, categoryLevels);
    }

    public static string AccountId(int accountId) => $"konto:{accountId}";

    /// <summary>Ausgabe eines Kontos in einer Kategorie nach Verrechnung, mit den Buchungsteilen für die Gegenseiten.</summary>
    private sealed record Expense(int AccountId, int? CategoryId, decimal Amount, IReadOnlyList<ReportEntry> Entries);

    /// <summary>Einnahmen links je Kategorie – je Konto und Kategorie verrechnet.</summary>
    /// <returns>Die Ausgaben je Konto und Kategorie für den Baum rechts.</returns>
    private static List<Expense> AddCategories(GraphBuilder graph, IEnumerable<ReportEntry> entries, CategoryClassifier classifier)
    {
        var hierarchy = classifier.Hierarchy;
        var groups = entries
            .Select(e => (Entry: e, CategoryId: e.CategoryId is { } id && hierarchy.Find(id) is not null ? e.CategoryId : null))
            .GroupBy(x => (x.Entry.AccountId, x.CategoryId, Direction: classifier.DirectionOf(x.CategoryId, x.Entry.Amount)));

        var expenses = new List<Expense>();
        foreach (var group in groups)
        {
            var (accountId, categoryId, direction) = group.Key;
            var net = group.Sum(x => x.Entry.Amount);
            if (net > 0)
            {
                // Einnahme – oder Erstattungen, die die Ausgaben einer Kategorie übersteigen.
                graph.Link(graph.IncomeNode(categoryId, direction), AccountId(accountId), net);
            }
            else if (net < 0)
            {
                expenses.Add(new Expense(accountId, categoryId, -net, group.Select(x => x.Entry).ToList()));
            }
        }
        return expenses;
    }

    /// <summary>
    /// Konto → Hauptkategorie je Konto, darunter Kategorie → Unterkategorie über alle Konten, höchstens
    /// <paramref name="maxLevels"/> Ebenen tief.
    /// </summary>
    /// <returns>Ebenen des vollständigen Baums.</returns>
    private static int AddExpenseTree(GraphBuilder graph, List<Expense> expenses, int? maxLevels)
    {
        foreach (var uncategorized in expenses.Where(e => e.CategoryId is null).GroupBy(e => e.AccountId))
        {
            graph.Link(AccountId(uncategorized.Key), graph.UncategorizedExpenseNode(), uncategorized.Sum(e => e.Amount));
        }
        var categorized = expenses.Where(e => e.CategoryId is not null).Select(e => (e.AccountId, CategoryId: e.CategoryId!.Value, e.Amount)).ToList();
        var hierarchy = graph.Hierarchy;

        foreach (var root in categorized.GroupBy(e => (e.AccountId, Root: hierarchy.RootOf(e.CategoryId).Id)))
        {
            graph.Link(AccountId(root.Key.AccountId), graph.ExpenseNode(root.Key.Root), root.Sum(e => e.Amount));
        }
        var byAncestor = categorized
            .SelectMany(e => hierarchy.AncestorsAndSelf(e.CategoryId).Select(c => (Category: c, e.Amount)))
            .Where(x => x.Category.ParentId is not null && LevelOf(hierarchy, x.Category.Id) <= (maxLevels ?? int.MaxValue))
            .GroupBy(x => x.Category);
        foreach (var child in byAncestor)
        {
            graph.Link(graph.ExpenseNode(child.Key.ParentId!.Value), graph.ExpenseNode(child.Key.Id), child.Sum(x => x.Amount));
        }
        return categorized.Select(e => LevelOf(hierarchy, e.CategoryId)).DefaultIfEmpty(0).Max();
    }

    private static int LevelOf(CategoryHierarchy hierarchy, int categoryId) => hierarchy.DepthOf(categoryId) + 1;

    /// <summary>
    /// Hinter jeder angezeigten Ausgabenkategorie ihre Gegenseiten, nach Betrag absteigend, höchstens
    /// <see cref="CounterpartiesPerCategory"/>; der Rest als „Weitere“. Grundlage ist der Betrag, der an der Kategorie endet
    /// (nicht an Unterkategorien weiterfließt) – Gegenseiten, deren Erstattungen überwiegen, mindern ihn und gehen in „Weitere“ auf.
    /// </summary>
    private static void AddCounterparties(GraphBuilder graph, List<Expense> expenses, int? maxLevels)
    {
        foreach (var byNode in expenses.GroupBy(e => graph.ShownExpenseNode(e.CategoryId, maxLevels)))
        {
            var ending = byNode.Sum(e => e.Amount);
            var candidates = byNode.SelectMany(e => e.Entries)
                .GroupBy(e => CounterpartyRanking.Normalize(e.Counterparty))
                .Select(g => (Key: g.Key, Entries: g.ToList(), Amount: -g.Sum(e => e.Amount)))
                .Where(c => c.Amount > 0)
                .OrderByDescending(c => c.Amount)
                .ToList();

            var shown = new List<string>();
            var shownAmount = 0m;
            var others = new List<string>();
            foreach (var (key, entries, amount) in candidates)
            {
                var label = key.Length == 0 ? CounterpartyRanking.UnknownName : CounterpartyRanking.MostCommonSpelling(entries);
                if (shown.Count < CounterpartiesPerCategory && shownAmount + amount <= ending)
                {
                    graph.Link(byNode.Key, graph.CounterpartyNode(byNode.Key, key, label), amount);
                    shown.Add(label);
                    shownAmount += amount;
                }
                else
                {
                    others.Add(label);
                }
            }
            if (ending > shownAmount)
            {
                graph.Link(byNode.Key, graph.OtherCounterpartiesNode(byNode.Key, others), ending - shownAmount);
            }
        }
    }

    /// <summary>Umbuchungen als „← Quellkonto“ links und „→ Zielkonto“ rechts; Wertpapierhandel als Kauf bzw. Verkauf.</summary>
    private static void AddExcluded(GraphBuilder graph, IEnumerable<ExcludedBooking> excluded, IReadOnlyDictionary<int, string> accountNames)
    {
        foreach (var group in excluded.GroupBy(e => (e.AccountId, e.Kind, e.PartnerAccountId, Incoming: e.Amount > 0)))
        {
            var amount = Math.Abs(group.Sum(e => e.Amount));
            var (accountId, kind, partner, incoming) = group.Key;
            var label = kind == TransactionKind.SecurityTrade
                ? incoming ? "← Wertpapierverkauf" : "→ Wertpapierkauf"
                : (incoming ? "← " : "→ ") + (partner is { } partnerId && accountNames.TryGetValue(partnerId, out var name) ? name : "Umbuchung");
            var nodeId = $"{(incoming ? "zu" : "ab")}:{kind}:{partner?.ToString(CultureInfo.InvariantCulture) ?? "-"}";
            if (incoming)
            {
                graph.Link(graph.Node(nodeId, label, 0), AccountId(accountId), amount);
            }
            else
            {
                graph.Link(AccountId(accountId), graph.Node(nodeId, label, FirstCategoryColumn), amount);
            }
        }
    }

    /// <summary>Anfangs- und Endbestand je Konto; negative Salden nur als Hinweis.</summary>
    private static List<string> AddBalances(GraphBuilder graph, IReadOnlyList<MoneyFlowAccount> accounts)
    {
        var hints = new List<string>();
        foreach (var account in accounts)
        {
            if (account.StartBalance > 0)
            {
                graph.Link(graph.Node(StartId, "Anfangssaldo", 0), AccountId(account.Id), account.StartBalance);
            }
            if (account.EndBalance > 0)
            {
                graph.Link(AccountId(account.Id), graph.Node(EndId, "Endbestand", FirstCategoryColumn), account.EndBalance);
            }
            if (account.StartBalance < 0 || account.EndBalance < 0)
            {
                hints.Add(string.Format(German, "{0} hat einen negativen Saldo (Anfang {1:N2} €, Ende {2:N2} €) – dargestellt sind nur die Bewegungen.",
                    account.Name, account.StartBalance, account.EndBalance));
            }
        }
        return hints;
    }

    /// <summary>Sammelt Knoten und Bänder; gleiche Knoten-Ids und gleiche Bänder werden zusammengefasst.</summary>
    private sealed class GraphBuilder(CategoryHierarchy hierarchy)
    {
        private readonly Dictionary<string, SankeyNode> _nodes = [];
        private readonly Dictionary<(string, string), decimal> _links = [];

        public CategoryHierarchy Hierarchy => hierarchy;

        public IReadOnlyList<SankeyLink> Links => _links.Select(l => new SankeyLink(l.Key.Item1, l.Key.Item2, l.Value)).ToList();

        public string Node(string id, string label, int column, string? color = null, bool canMerge = false, IReadOnlyList<string>? members = null)
        {
            _nodes.TryAdd(id, new SankeyNode(id, label, column, color, canMerge, members));
            return id;
        }

        public void Link(string source, string target, decimal amount)
        {
            if (amount > 0)
            {
                _links[(source, target)] = _links.GetValueOrDefault((source, target)) + amount;
            }
        }

        public string IncomeNode(int? categoryId, CategoryDirection direction) => categoryId is { } id
            ? Node($"ein:{id}", hierarchy.Find(id)!.Name, 0, hierarchy.ColorOf(id), canMerge: true)
            : Node("ein:-", direction == CategoryDirection.Income ? "Einnahmen ohne Kategorie" : "Erstattungen ohne Kategorie", 0, canMerge: true);

        public string ExpenseNode(int categoryId) => Node($"aus:{categoryId}", hierarchy.Find(categoryId)!.Name,
            FirstCategoryColumn + hierarchy.DepthOf(categoryId), hierarchy.ColorOf(categoryId), canMerge: true);

        public string UncategorizedExpenseNode() => Node("aus:-", "Ohne Kategorie", FirstCategoryColumn, canMerge: true);

        /// <summary>Knoten, an dem eine Ausgabe dieser Kategorie endet: sie selbst oder ihr Vorfahr auf der tiefsten gezeigten Ebene.</summary>
        public string ShownExpenseNode(int? categoryId, int? maxLevels)
        {
            if (categoryId is not { } id)
            {
                return UncategorizedExpenseNode();
            }
            var path = hierarchy.AncestorsAndSelf(id).Reverse().ToList();
            return ExpenseNode(path[Math.Min(path.Count, maxLevels ?? int.MaxValue) - 1].Id);
        }

        /// <summary>Gegenseite eine Spalte rechts ihrer Kategorie, in deren Farbe.</summary>
        public string CounterpartyNode(string categoryNodeId, string key, string label)
        {
            var category = _nodes[categoryNodeId];
            return Node($"{CounterpartyPrefix}{categoryNodeId}:{key}", label, category.Column + 1, category.Color, canMerge: true);
        }

        public string OtherCounterpartiesNode(string categoryNodeId, IReadOnlyList<string> names)
        {
            var category = _nodes[categoryNodeId];
            var members = names.Count <= OtherCounterpartyNames
                ? names
                : [.. names.Take(OtherCounterpartyNames), string.Format(German, "… und {0} weitere", names.Count - OtherCounterpartyNames)];
            return Node($"{OtherCounterpartiesPrefix}{categoryNodeId}", "Weitere", category.Column + 1, category.Color, canMerge: true, members);
        }

        public MoneyFlowCheck Check(MoneyFlowAccount account)
        {
            var id = AccountId(account.Id);
            var inflow = _links.Where(l => l.Key.Item2 == id && l.Key.Item1 != StartId).Sum(l => l.Value);
            var outflow = _links.Where(l => l.Key.Item1 == id && l.Key.Item2 != EndId).Sum(l => l.Value);
            return new MoneyFlowCheck(account.Id, account.Name, account.StartBalance, inflow, outflow, account.EndBalance);
        }

        /// <summary>
        /// Je Spalte: Anfangssaldo oben und Endbestand unten, Umbuchungen nach den Kategorien, sonst nach Betrag absteigend.
        /// Unterkategorien stehen in der Reihenfolge ihrer Eltern, damit sich die Bänder nicht kreuzen.
        /// </summary>
        public IReadOnlyList<SankeyNode> OrderedNodes()
        {
            var links = Links;
            var values = SankeyLayout.Values(_nodes.Values, links);
            var treeRank = TreeRank(links, values);
            return _nodes.Values
                .OrderBy(n => n.Column)
                .ThenBy(n => Group(n.Id))
                .ThenBy(n => treeRank.GetValueOrDefault(n.Id, int.MaxValue))
                .ThenByDescending(n => values[n.Id])
                .ToList();
        }

        private static int Group(string id) => id == StartId ? 0
            : id == EndId ? 3
            : id.StartsWith("zu:", StringComparison.Ordinal) || id.StartsWith("ab:", StringComparison.Ordinal) ? 2
            : 1;

        /// <summary>
        /// Rang der Ausgabenkategorien und ihrer Gegenseiten beim Durchlaufen des Baums, Geschwister nach Betrag absteigend,
        /// „Weitere“ zuletzt.
        /// </summary>
        private Dictionary<string, int> TreeRank(IReadOnlyList<SankeyLink> links, Dictionary<string, decimal> values)
        {
            var children = links.Where(l => IsCategory(l.SourceId) && (IsCategory(l.TargetId) || IsCounterparty(l.TargetId)))
                .GroupBy(l => l.SourceId)
                .ToDictionary(g => g.Key, g => g.Select(l => l.TargetId)
                    .OrderBy(id => id.StartsWith(OtherCounterpartiesPrefix, StringComparison.Ordinal))
                    .ThenByDescending(id => values[id])
                    .ToList());
            var rank = new Dictionary<string, int>();
            void Visit(string id)
            {
                rank[id] = rank.Count;
                foreach (var child in children.GetValueOrDefault(id, []))
                {
                    Visit(child);
                }
            }
            foreach (var root in _nodes.Values.Where(n => IsCategory(n.Id) && n.Column == FirstCategoryColumn).OrderByDescending(n => values[n.Id]))
            {
                Visit(root.Id);
            }
            return rank;
        }

        private static bool IsCategory(string id) => id.StartsWith("aus:", StringComparison.Ordinal);

        private static bool IsCounterparty(string id) =>
            id.StartsWith(CounterpartyPrefix, StringComparison.Ordinal) || id.StartsWith(OtherCounterpartiesPrefix, StringComparison.Ordinal);
    }
}
