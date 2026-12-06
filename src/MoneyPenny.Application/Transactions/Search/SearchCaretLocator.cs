namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Der Suchbegriff, in dem der Cursor steht: Bereich im Text und das bis zum Cursor Getippte.</summary>
internal sealed record SearchCaret(int Start, int End, string Typed);

/// <summary>
/// Findet den Begriff am Cursor nach denselben Regeln wie <see cref="SearchTokenizer"/>, aber ohne Fehler bei unfertiger
/// Eingabe (offenes Anführungszeichen, Kennung ohne Wert) – gesucht wird ja während des Tippens.
/// </summary>
internal static class SearchCaretLocator
{
    public static SearchCaret Locate(string text, int caret)
    {
        var pos = 0;
        while (true)
        {
            pos = SkipToTerm(text, pos, caret);
            if (pos == caret && !StartsTerm(text, pos))
            {
                return new SearchCaret(caret, caret, "");
            }
            var end = TermEnd(text, pos);
            if (end >= caret)
            {
                return new SearchCaret(pos, end, text[pos..caret]);
            }
            pos = end;
        }
    }

    /// <summary>Ende der Buchstabenfolge ab <paramref name="start"/>, z. B. einer Kennung vor dem Doppelpunkt.</summary>
    public static int LettersEnd(string text, int start)
    {
        var end = start;
        while (end < text.Length && char.IsLetter(text[end]))
        {
            end++;
        }
        return end;
    }

    private static int SkipToTerm(string text, int pos, int caret)
    {
        while (pos < caret && !StartsTerm(text, pos))
        {
            pos++;
        }
        return pos;
    }

    private static bool StartsTerm(string text, int pos) =>
        pos < text.Length && !IsSeparator(text[pos]) && !IsNegation(text, pos);

    private static bool IsSeparator(char c) => char.IsWhiteSpace(c) || c is '(' or ')' or '|';

    /// <summary>Wie <c>SearchTokenizer.StartsNegation</c>: <c>-rewe</c> verneint, <c>-50</c> ist ein Betrag.</summary>
    private static bool IsNegation(string text, int pos)
    {
        if (text[pos] != '-' || pos + 1 >= text.Length)
        {
            return false;
        }
        var next = text[pos + 1];
        return !char.IsWhiteSpace(next) && !char.IsDigit(next) && next is not (',' or '.' or ')' or '|');
    }

    private static int TermEnd(string text, int start)
    {
        var pos = AfterFieldPrefix(text, start);
        if (pos < text.Length && text[pos] == '=')
        {
            pos++;
        }
        if (pos >= text.Length)
        {
            return pos;
        }
        return text[pos] switch
        {
            '"' => DelimitedEnd(text, pos, '"'),
            '/' => DelimitedEnd(text, pos, '/'),
            _ => WordEnd(text, pos),
        };
    }

    private static int AfterFieldPrefix(string text, int start)
    {
        var end = LettersEnd(text, start);
        return end > start && end < text.Length && text[end] == ':' && SearchFields.Find(text[start..end]) is not null
            ? end + 1
            : start;
    }

    private static int WordEnd(string text, int pos)
    {
        while (pos < text.Length && !IsSeparator(text[pos]) && text[pos] != '"')
        {
            pos++;
        }
        return pos;
    }

    /// <summary>Ende hinter dem schließenden Zeichen; fehlt es, reicht der Begriff bis zum Textende.</summary>
    private static int DelimitedEnd(string text, int open, char delimiter)
    {
        var pos = open + 1;
        while (pos < text.Length && text[pos] != delimiter)
        {
            pos += text[pos] == '\\' && delimiter == '/' && pos + 1 < text.Length ? 2 : 1;
        }
        return pos < text.Length ? pos + 1 : text.Length;
    }
}
