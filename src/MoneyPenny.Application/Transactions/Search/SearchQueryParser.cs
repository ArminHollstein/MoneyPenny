namespace MoneyPenny.Application.Transactions.Search;

/// <summary>
/// Rekursiver Abstieg über die Tokens. Vorrang: NICHT vor UND vor ODER; Begriffe ohne Operator dazwischen sind
/// UND-verknüpft.
/// <code>
/// oder  := und (ODER und)*
/// und   := nicht ((UND)? nicht)*
/// nicht := NICHT nicht | basis
/// basis := ( oder ) | Begriff
/// </code>
/// </summary>
internal sealed class SearchQueryParser(IReadOnlyList<Token> tokens, int textLength)
{
    private int _index;

    private Token? Current => _index < tokens.Count ? tokens[_index] : null;

    public ISearchNode Parse()
    {
        var root = ParseOr();
        if (Current is { } extra)
        {
            throw new SearchQueryException(extra.Kind == TokenKind.Close
                ? "Zu dieser „)“ fehlt die öffnende Klammer."
                : $"Unerwartet: „{extra.Text}“.", extra.Position);
        }
        return root;
    }

    private ISearchNode ParseOr()
    {
        var left = ParseAnd();
        while (Current is { Kind: TokenKind.Or })
        {
            _index++;
            left = new OrNode(left, ParseAnd());
        }
        return left;
    }

    private ISearchNode ParseAnd()
    {
        var left = ParseNot();
        while (true)
        {
            if (Current is { Kind: TokenKind.And })
            {
                _index++;
            }
            else if (Current is not { Kind: TokenKind.Term or TokenKind.Not or TokenKind.Open })
            {
                return left;
            }
            left = new AndNode(left, ParseNot());
        }
    }

    private ISearchNode ParseNot()
    {
        if (Current is { Kind: TokenKind.Not })
        {
            _index++;
            return new NotNode(ParseNot());
        }
        return ParsePrimary();
    }

    private ISearchNode ParsePrimary()
    {
        var token = Current ?? throw MissingTermAtEnd();
        _index++;
        switch (token.Kind)
        {
            case TokenKind.Term:
                return CreateTermNode(token.Term!);
            case TokenKind.Open:
                if (Current is { Kind: TokenKind.Close })
                {
                    throw new SearchQueryException("Die Klammer ist leer.", token.Position);
                }
                var inner = ParseOr();
                if (Current is not { Kind: TokenKind.Close })
                {
                    throw new SearchQueryException("Die Klammer „(“ wird nicht geschlossen.", token.Position);
                }
                _index++;
                return inner;
            case TokenKind.Close:
                throw new SearchQueryException("Zu dieser „)“ fehlt die öffnende Klammer.", token.Position);
            default:
                throw new SearchQueryException($"Vor „{token.Text}“ fehlt ein Suchbegriff.", token.Position);
        }
    }

    private static ISearchNode CreateTermNode(SearchTerm term) =>
        term.Field?.CreateNode(term) ?? AnyFieldNode.For(term);

    /// <summary>Ausdruck endet nach einem Operator, z. B. „rewe ODER“.</summary>
    private SearchQueryException MissingTermAtEnd()
    {
        var last = tokens[^1];
        return new SearchQueryException($"Nach „{last.Text}“ fehlt ein Suchbegriff.", Math.Min(last.Position, textLength - 1));
    }
}
