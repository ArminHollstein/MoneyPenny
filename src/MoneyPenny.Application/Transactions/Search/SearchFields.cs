using MoneyPenny.Application.Formatting;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>
/// Ein Feld, auf das sich ein Suchbegriff per Kennung einschränken lässt (<c>t:urlaub</c>). Jedes Feld liest seinen
/// Suchwert selbst (Strategy) – ein neues Feld ist ein Eintrag in <see cref="SearchFields.All"/>.
/// </summary>
public abstract class SearchField(IReadOnlyList<string> keys, string description, string example)
{
    /// <summary>Kennungen ohne Doppelpunkt, die erste ist die Kurzform.</summary>
    public IReadOnlyList<string> Keys { get; } = keys;

    /// <summary>Alle Kennungen zum Anzeigen, z. B. <c>t:  tag:</c> (Syntaxhilfe, Autovervollständigung).</summary>
    public string KeyLabel => string.Join("  ", Keys.Select(k => k + ":"));

    public string Description { get; } = description;
    public string Example { get; } = example;

    internal abstract ISearchNode CreateNode(SearchTerm term);

    /// <summary>Bedingung „dieses Feld ist leer“ für <c>ohne:</c>; <c>null</c>, wenn das Feld immer einen Wert hat.</summary>
    internal virtual ISearchNode? CreateEmptyNode() => null;

    /// <summary>Werte, die die Autovervollständigung nach der Kennung vorschlägt; leer, wenn es keine sinnvollen gibt.</summary>
    internal virtual IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data) => [];
}

/// <summary>Textfeld(er) einer Buchung; Vergleich per enthält, genau oder Regex.</summary>
internal sealed class TextSearchField(IReadOnlyList<string> keys, string description, string example,
    Func<Transaction, SearchContext, IEnumerable<string?>> values,
    Func<Transaction, bool>? isEmpty = null,
    Func<ISearchCompletionData, IEnumerable<SearchCompletionValue>>? completions = null) : SearchField(keys, description, example)
{
    public Func<Transaction, SearchContext, IEnumerable<string?>> Values { get; } = values;

    internal override ISearchNode CreateNode(SearchTerm term) => new TextNode(Values, TextMatcher.For(term));

    internal override IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data) =>
        completions?.Invoke(data) ?? [];

    internal override ISearchNode? CreateEmptyNode() => new PredicateNode((t, context) =>
        isEmpty?.Invoke(t) ?? !Values(t, context).Any(text => !string.IsNullOrWhiteSpace(text)));
}

/// <summary>Betrag ohne Vorzeichen: <c>50</c>, <c>&gt;100</c>, <c>&lt;=20</c>, <c>10..50</c>.</summary>
internal sealed class AmountSearchField() : SearchField(["b", "betrag"], "Betrag ohne Vorzeichen, mit Vergleich oder Bereich",
    "b:>100, b:10..50")
{
    internal override ISearchNode CreateNode(SearchTerm term)
    {
        if (term.Kind == TermValueKind.Regex)
        {
            throw new SearchQueryException("Beim Betrag ist keine Regex möglich – z. B. b:>100 oder b:10..50.", term.Position);
        }
        var value = term.Value.Trim();
        var range = value.Split("..");
        if (range.Length == 2)
        {
            var (from, to) = (Parse(range[0], term), Parse(range[1], term));
            return new AmountNode(Math.Min(from, to), Math.Max(from, to));
        }
        return value switch
        {
            _ when value.StartsWith(">=") => new AmountNode(Parse(value[2..], term), null),
            _ when value.StartsWith("<=") => new AmountNode(null, Parse(value[2..], term)),
            _ when value.StartsWith('>') => new AmountNode(Parse(value[1..], term), null, minInclusive: false),
            _ when value.StartsWith('<') => new AmountNode(null, Parse(value[1..], term), maxInclusive: false),
            _ => new AmountNode(Parse(value, term), Parse(value, term)),
        };
    }

    private static decimal Parse(string text, SearchTerm term) => AmountParser.TryParse(text, out var amount)
        ? Math.Abs(amount)
        : throw new SearchQueryException($"„{term.Value}“ ist kein Betrag – z. B. b:50, b:>100 oder b:10..50.", term.Position);
}

/// <summary>Datumsfeld: <c>7.10.2026</c>, <c>10.2026</c>, <c>2026</c>, <c>1.10.2026..15.10.2026</c>, <c>&gt;=1.10.2026</c>.</summary>
internal sealed class DateSearchField(IReadOnlyList<string> keys, string description, string example,
    Func<Transaction, DateOnly?> selector, bool canBeEmpty = false) : SearchField(keys, description, example)
{
    internal override ISearchNode CreateNode(SearchTerm term)
    {
        if (term.Kind == TermValueKind.Regex)
        {
            throw new SearchQueryException("Beim Datum ist keine Regex möglich – z. B. 7.10.2026, 10.2026 oder 2026.", term.Position);
        }
        return SearchDates.ParseExpression(term.Value) is { } range
            ? new DateNode(selector, range.From, range.To)
            : throw new SearchQueryException(
                $"„{term.Value}“ ist kein Datum – z. B. 7.10.2026, 10.2026, 2026, 1.10.2026..15.10.2026 oder >=1.10.2026.", term.Position);
    }

    internal override ISearchNode? CreateEmptyNode() => canBeEmpty ? new PredicateNode((t, _) => selector(t) is null) : null;

    internal override IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data)
    {
        var today = data.Today;
        var lastMonth = today.AddMonths(-1);
        return
        [
            new($"{today.Day}.{today.Month}.{today.Year}", "Heute"),
            new($"{today.Month}.{today.Year}", "Dieser Monat"),
            new($"{lastMonth.Month}.{lastMonth.Year}", "Vormonat"),
            new($"{today.Year}", "Dieses Jahr"),
            new($"{today.Year - 1}", "Vorjahr"),
        ];
    }
}

/// <summary>Fixkosten oder variable Kosten (<c>kosten:fix</c>, <c>kosten:var</c>).</summary>
internal sealed class CostKindSearchField() : SearchField(["kosten"], "Fixkosten oder variable Kosten (wie in der Auswertung)",
    "kosten:fix, kosten:var")
{
    internal override ISearchNode CreateNode(SearchTerm term) => term.Value.ToLowerInvariant() switch
    {
        "fix" or "fixkosten" => new CostKindNode(CostKind.Fixed),
        "var" or "variabel" or "variable" => new CostKindNode(CostKind.Variable),
        _ => throw new SearchQueryException($"„kosten:“ erwartet fix oder var, nicht „{term.Value}“.", term.Position),
    };

    internal override IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data) =>
        [new("fix", "Fixkosten"), new("var", "Variable Kosten")];
}

/// <summary>Art der Buchung: Einnahme, Ausgabe, Umbuchung, Wertpapierhandel oder Wertentwicklung (<c>art:ein</c>).</summary>
internal sealed class TypeSearchField() : SearchField(["art"], "Einnahme, Ausgabe, Umbuchung, Wertpapierhandel oder Wertentwicklung",
    "art:ein, art:aus, art:umb, art:wp, art:wert")
{
    internal override ISearchNode CreateNode(SearchTerm term) => term.Value.ToLowerInvariant() switch
    {
        "ein" or "einnahme" or "einnahmen" => new TypeNode(TransactionType.Income),
        "aus" or "ausgabe" or "ausgaben" => new TypeNode(TransactionType.Expense),
        "umb" or "umbuchung" or "umbuchungen" => new TypeNode(TransactionType.Transfer),
        "wp" or "wertpapier" or "wertpapiere" => new TypeNode(TransactionType.SecurityTrade),
        "wert" or "wertentwicklung" => new TypeNode(TransactionType.Valuation),
        _ => throw new SearchQueryException($"„art:“ erwartet ein, aus, umb, wp oder wert, nicht „{term.Value}“.", term.Position),
    };

    internal override IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data) =>
        [new("ein", "Einnahme"), new("aus", "Ausgabe"), new("umb", "Umbuchung"), new("wp", "Wertpapierhandel"), new("wert", "Wertentwicklung")];
}

/// <summary>Merkmal, das zutrifft (<c>aufgeteilt:ja</c>) oder nicht (<c>aufgeteilt:nein</c>).</summary>
internal sealed class YesNoSearchField(string key, string description, Func<Transaction, SearchContext, bool> applies)
    : SearchField([key], description, $"{key}:ja, {key}:nein")
{
    internal override ISearchNode CreateNode(SearchTerm term) => term.Value.ToLowerInvariant() switch
    {
        "ja" => new PredicateNode(applies),
        "nein" => new PredicateNode((t, context) => !applies(t, context)),
        _ => throw new SearchQueryException($"„{key}:“ erwartet ja oder nein, nicht „{term.Value}“.", term.Position),
    };

    internal override IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data) => [new("ja"), new("nein")];
}

/// <summary>Buchungen, bei denen ein Feld leer ist: <c>ohne:k</c> (ohne Kategorie), <c>ohne:t</c> (ohne Tag) …</summary>
internal sealed class EmptyFieldSearchField() : SearchField(["ohne"], "Feld ist leer, z. B. ohne Kategorie, Tag oder Notiz",
    "ohne:k, ohne:t, ohne:n")
{
    internal override ISearchNode CreateNode(SearchTerm term) =>
        SearchFields.Find(term.Value)?.CreateEmptyNode()
        ?? throw new SearchQueryException(
            $"„ohne:“ kennt „{term.Value}“ nicht – möglich sind {string.Join(", ", SearchFields.EmptyableKeys)}.", term.Position);

    internal override IEnumerable<SearchCompletionValue> CompletionValues(ISearchCompletionData data) =>
        SearchFields.All.Where(f => f.CreateEmptyNode() is not null).Select(f => new SearchCompletionValue(f.Keys[0], f.Description));
}

/// <summary>Alle Felder mit Kennung; Begriffe ohne Kennung durchsuchen alle Textfelder.</summary>
public static class SearchFields
{
    public static IReadOnlyList<SearchField> All { get; } =
    [
        new TextSearchField(["t", "tag"], "Tags", "t:urlaub, t:=Urlaub",
            (t, _) => t.Tags.Select(tag => tag.Name),
            completions: data => Plain(data.Tags)),
        new TextSearchField(["e", "empf"], "Gegenseite (Empfänger oder Auftraggeber)", "e:rewe",
            (t, _) => [t.Counterparty],
            completions: data => Plain(data.Counterparties)),
        new TextSearchField(["z", "zweck"], "Verwendungszweck", "z:miete",
            (t, _) => [t.Purpose]),
        new TextSearchField(["bt"], "Buchungstext", "bt:lastschrift",
            (t, _) => [t.BookingText]),
        new TextSearchField(["n", "notiz"], "Notizen der Buchung und ihrer Aufteilung", "n:erstattet",
            (t, _) => t.Splits.Select(s => s.Note).Prepend(t.Notes)),
        new TextSearchField(["k", "kat"], "Kategorie samt Oberkategorien", "k:wohnen",
            (t, context) => CategoryPaths(t, context.Categories),
            isEmpty: t => t.Kind == TransactionKind.Regular && !t.IsCategorized,
            completions: data => data.Categories),
        new TextSearchField(["ko", "konto"], "Konto", "ko:giro",
            (t, _) => [t.Account?.Name],
            completions: data => Plain(data.Accounts)),
        new TextSearchField(["iban"], "IBAN der Gegenseite", "iban:DE89",
            (t, _) => [t.CounterpartyIban]),
        new TextSearchField(["i", "import"], "Name der Importdatei", "import:2026-10",
            (t, _) => [t.ImportBatch?.FileName],
            completions: data => Plain(data.ImportFiles)),
        new TextSearchField(["artikel"], "Artikel aus dem verknüpften Kassenbon (Name oder Bontext)", "artikel:kaffee",
            (t, context) => context.ArticlesOf(t.Id)),
        new AmountSearchField(),
        new DateSearchField(["d", "datum"], "Buchungsdatum: Tag, Monat, Jahr, Bereich oder Vergleich", "d:10.2026, d:1.10.2026..15.10.2026",
            t => t.BookingDate),
        new DateSearchField(["w", "valuta"], "Wertstellung (Schreibweise wie Datum)", "w:>=1.10.2026",
            t => t.ValueDate, canBeEmpty: true),
        new DateSearchField(["angelegt"], "Tag, an dem die Buchung angelegt wurde", "angelegt:7.10.2026",
            t => DateOnly.FromDateTime(t.CreatedAt)),
        new DateSearchField(["geändert", "geaendert"], "Tag der letzten Änderung (oder Anlage)", "geändert:>=1.11.2026",
            t => DateOnly.FromDateTime(t.LastChangedAt)),
        new TypeSearchField(),
        new CostKindSearchField(),
        new YesNoSearchField("aufgeteilt", "Buchung auf mehrere Kategorien aufgeteilt", (t, _) => t.IsSplit),
        new YesNoSearchField("vorgemerkt", "Von der Bank noch nicht gebucht (Vormerkung)", (t, _) => t.IsPending),
        new YesNoSearchField("bon", "Buchung mit verknüpftem Kassenbon", (t, context) => context.HasReceipt(t.Id)),
        new EmptyFieldSearchField(),
    ];

    /// <summary>Kennung ohne Doppelpunkt, Groß-/Kleinschreibung egal.</summary>
    public static SearchField? Find(string key) =>
        All.FirstOrDefault(f => f.Keys.Contains(key, StringComparer.OrdinalIgnoreCase));

    /// <summary>Kurzformen der Felder, die sich mit <c>ohne:</c> auf „leer“ prüfen lassen.</summary>
    internal static IEnumerable<string> EmptyableKeys => All.Where(f => f.CreateEmptyNode() is not null).Select(f => f.Keys[0]);

    private static IEnumerable<SearchCompletionValue> Plain(IEnumerable<string> values) =>
        values.Select(v => new SearchCompletionValue(v));

    internal static IEnumerable<string?> AllTexts(Transaction t, SearchContext context) =>
        All.OfType<TextSearchField>().SelectMany(f => f.Values(t, context));

    private static IEnumerable<string> CategoryPaths(Transaction t, CategoryClassifier categories) =>
        t.Splits.Select(s => s.CategoryId)
            .OfType<int>()
            .Where(id => categories.Hierarchy.Find(id) is not null)
            .Select(categories.Hierarchy.PathOf);
}
