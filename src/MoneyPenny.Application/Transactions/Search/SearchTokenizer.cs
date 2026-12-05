namespace MoneyPenny.Application.Transactions.Search;

internal enum TokenKind
{
    Term,
    And,
    Or,
    Not,
    Open,
    Close,
}

/// <summary>Wie der Suchwert geschrieben wurde: als Wort, als Phrase in Anführungszeichen oder als <c>/Regex/</c>.</summary>
internal enum TermValueKind
{
    Plain,
    Quoted,
    Regex,
}

/// <summary>Ein Suchbegriff, z. B. <c>t:=Urlaub</c>: Feld (<c>null</c> = alle Felder), Wert, Schreibweise, genauer Treffer.</summary>
internal sealed record SearchTerm(SearchField? Field, string Value, TermValueKind Kind, bool Exact, int Position)
{
    public string Prefix => Field is null ? "" : $"{Field.Keys[0]}:";
}

internal sealed record Token(TokenKind Kind, string Text, int Position, SearchTerm? Term = null);

/// <summary>Zerlegt den Suchtext in Begriffe, Operatoren und Klammern.</summary>
internal sealed class SearchTokenizer
{
    private static readonly Dictionary<string, TokenKind> OperatorWords = new(StringComparer.Ordinal)
    {
        ["UND"] = TokenKind.And,
        ["AND"] = TokenKind.And,
        ["ODER"] = TokenKind.Or,
        ["OR"] = TokenKind.Or,
        ["NICHT"] = TokenKind.Not,
        ["NOT"] = TokenKind.Not,
    };

    private readonly string _text;
    private int _pos;

    private SearchTokenizer(string text) => _text = text;

    public static IReadOnlyList<Token> Tokenize(string text) => new SearchTokenizer(text).ReadAll();

    private char Current => _text[_pos];
    private bool AtEnd => _pos >= _text.Length;

    private List<Token> ReadAll()
    {
        var tokens = new List<Token>();
        while (true)
        {
            while (!AtEnd && char.IsWhiteSpace(Current))
            {
                _pos++;
            }
            if (AtEnd)
            {
                return tokens;
            }
            tokens.Add(ReadToken());
        }
    }

    private Token ReadToken()
    {
        var start = _pos;
        switch (Current)
        {
            case '(':
                _pos++;
                return new Token(TokenKind.Open, "(", start);
            case ')':
                _pos++;
                return new Token(TokenKind.Close, ")", start);
            case '|':
                _pos++;
                return new Token(TokenKind.Or, "|", start);
            case '-' when StartsNegation():
                _pos++;
                return new Token(TokenKind.Not, "-", start);
            default:
                return ReadTerm();
        }
    }

    /// <summary><c>-rewe</c> verneint, <c>-50</c> bleibt ein Betrag und ein einzelnes <c>-</c> ein Suchwort.</summary>
    private bool StartsNegation()
    {
        if (_pos + 1 >= _text.Length)
        {
            return false;
        }
        var next = _text[_pos + 1];
        return !char.IsWhiteSpace(next) && !char.IsDigit(next) && next is not (',' or '.' or ')' or '|');
    }

    private Token ReadTerm()
    {
        var start = _pos;
        var field = ReadFieldPrefix();
        var exact = false;
        if (!AtEnd && Current == '=')
        {
            exact = true;
            _pos++;
        }

        var (value, kind) = AtEnd ? ("", TermValueKind.Plain) : Current switch
        {
            '"' => (ReadDelimited('"', "Das Anführungszeichen wird nicht geschlossen."), TermValueKind.Quoted),
            '/' => (ReadDelimited('/', "Die Regex wird nicht mit / abgeschlossen."), TermValueKind.Regex),
            _ => (ReadWord(), TermValueKind.Plain),
        };

        if (field is null && !exact && kind == TermValueKind.Plain && OperatorWords.TryGetValue(value, out var op))
        {
            return new Token(op, value, start);
        }
        if (value.Length == 0)
        {
            throw new SearchQueryException(field is null
                ? "Hier fehlt ein Suchwert."
                : $"Nach „{_text[start.._pos]}“ fehlt ein Suchwert.", start);
        }
        return new Token(TokenKind.Term, _text[start.._pos], start, new SearchTerm(field, value, kind, exact, start));
    }

    /// <summary>Liest eine bekannte Kennung wie <c>t:</c>; bei unbekannter (<c>12:30</c>, <c>abc:def</c>) bleibt alles Suchtext.</summary>
    private SearchField? ReadFieldPrefix()
    {
        var end = _pos;
        while (end < _text.Length && char.IsLetter(_text[end]))
        {
            end++;
        }
        if (end == _pos || end >= _text.Length || _text[end] != ':')
        {
            return null;
        }
        var field = SearchFields.Find(_text[_pos..end]);
        if (field is not null)
        {
            _pos = end + 1;
        }
        return field;
    }

    private string ReadWord()
    {
        var start = _pos;
        while (!AtEnd && !char.IsWhiteSpace(Current) && Current is not ('(' or ')' or '|' or '"'))
        {
            _pos++;
        }
        return _text[start.._pos];
    }

    /// <summary>Liest bis zum schließenden Zeichen; <c>\/</c> in einer Regex bleibt Teil des Musters.</summary>
    private string ReadDelimited(char delimiter, string unterminatedMessage)
    {
        var open = _pos;
        _pos++;
        var start = _pos;
        while (!AtEnd && Current != delimiter)
        {
            _pos += Current == '\\' && delimiter == '/' && _pos + 1 < _text.Length ? 2 : 1;
        }
        if (AtEnd)
        {
            throw new SearchQueryException(unterminatedMessage, open);
        }
        var value = _text[start.._pos];
        _pos++;
        return delimiter == '/' ? value.Replace("\\/", "/") : value;
    }
}
