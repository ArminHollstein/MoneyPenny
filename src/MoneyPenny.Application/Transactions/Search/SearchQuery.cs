using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>
/// Gelesener Suchtext der Buchungsseite: Freitext in allen Feldern, Kennungen (<c>t:urlaub</c>), genaue Treffer
/// (<c>t:=Urlaub</c>), Phrasen, Regex (<c>z:/^SEPA/</c>), Beträge (<c>b:&gt;100</c>), Kostenart (<c>kosten:fix</c>)
/// sowie UND/ODER/NICHT (auch AND/OR/NOT, <c>|</c>, <c>-</c>) und Klammern.
/// </summary>
public sealed class SearchQuery
{
    private readonly ISearchNode? _root;

    private SearchQuery(ISearchNode? root) => _root = root;

    /// <summary>Leerer Suchtext – passt auf jede Buchung.</summary>
    public static SearchQuery Empty { get; } = new(null);

    /// <exception cref="SearchQueryException">Der Text lässt sich nicht lesen.</exception>
    public static SearchQuery Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Empty;
        }
        var tokens = SearchTokenizer.Tokenize(text);
        return new SearchQuery(new SearchQueryParser(tokens, text.Length).Parse());
    }

    /// <summary>
    /// Nur einfache Begriffe ohne Kennung, Operator, Klammer oder Regex – nur dann ist der Text auch ein brauchbarer
    /// Suchbegriff für „Suchen &amp; Ersetzen“.
    /// </summary>
    public static bool IsPlainText(string? text)
    {
        try
        {
            return SearchTokenizer.Tokenize(text ?? "")
                .All(t => t.Term is { Field: null, Exact: false, Kind: TermValueKind.Plain });
        }
        catch (SearchQueryException)
        {
            return false;
        }
    }

    public bool Matches(Transaction t, SearchContext context) => _root?.Matches(t, context) ?? true;

    /// <summary>Ohne Bon-Daten – <c>bon:</c> und <c>artikel:</c> finden dann nichts.</summary>
    public bool Matches(Transaction t, CategoryClassifier categories) => Matches(t, new SearchContext(categories));

    /// <summary>Kein Suchtext – dann braucht die Suche auch keine Bon-Daten.</summary>
    public bool IsEmpty => _root is null;
}
