namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Ein Vorschlag: einzusetzender Text, Anzeige in der Liste, Beschreibung und optional Farbe (Kategorie).</summary>
public sealed record SearchCompletionItem(string InsertText, string Label, string Description, string? Color = null);

/// <summary>Vorschläge für den Bereich <see cref="Start"/> … <see cref="Start"/> + <see cref="Length"/> im Suchtext.</summary>
public sealed record SearchCompletionResult(int Start, int Length, IReadOnlyList<SearchCompletionItem> Items)
{
    public static SearchCompletionResult None { get; } = new(0, 0, []);

    public bool HasItems => Items.Count > 0;

    /// <summary>Setzt den Vorschlag ein und liefert den neuen Text samt Cursor dahinter.</summary>
    public (string Text, int Caret) Apply(string text, SearchCompletionItem item) =>
        (text[..Start] + item.InsertText + text[(Start + Length)..], Start + item.InsertText.Length);
}

/// <summary>
/// Autovervollständigung im Suchfeld in zwei Stufen: Steht der Cursor am Ende eines Wortanfangs wie <c>ka</c>, werden
/// die passenden Kennungen (<c>kat:</c>) vorgeschlagen; nach dem Doppelpunkt die Werte des Felds (Kategorien, Tags,
/// <c>ein</c>/<c>aus</c> …). Freie Suchwörter ohne passende Kennung (<c>rewe</c>) ergeben keine Vorschläge.
/// </summary>
public static class SearchCompletion
{
    /// <summary>Höchstzahl der Wertvorschläge, nach dem Filtern auf das Getippte.</summary>
    public const int MaxValues = 20;

    /// <param name="data">Werte aus den Daten des Nutzers; <c>null</c> = nur feste Werte und Datumsvorschläge.</param>
    /// <param name="requested">Ausdrücklich angefordert (Strg+Leertaste): dann auch ohne getippten Anfang alle Kennungen.</param>
    public static SearchCompletionResult Suggest(string? text, int caret, ISearchCompletionData? data = null, bool requested = false)
    {
        text ??= "";
        caret = Math.Clamp(caret, 0, text.Length);
        var term = SearchCaretLocator.Locate(text, caret);
        return SuggestKeys(text, term, caret, requested)
            ?? SuggestValues(text, term, caret, data ?? SearchCompletionData.Empty)
            ?? SearchCompletionResult.None;
    }

    private static SearchCompletionResult? SuggestKeys(string text, SearchCaret term, int caret, bool requested)
    {
        if (!term.Typed.All(char.IsLetter) || (term.Typed.Length == 0 && !requested))
        {
            return null;
        }
        var keyEnd = SearchCaretLocator.LettersEnd(text, term.Start);
        var hasColon = keyEnd < text.Length && text[keyEnd] == ':';
        if (!hasColon && (caret < keyEnd || keyEnd < term.End))
        {
            return null;
        }
        var replaceEnd = hasColon ? keyEnd + 1 : term.Typed.Length == 0 ? caret : keyEnd;
        var items = MatchingKeys(term.Typed);
        return IsNoOp(items, text[term.Start..replaceEnd]) ? null : new SearchCompletionResult(term.Start, replaceEnd - term.Start, items);
    }

    /// <summary>Werte nach <c>kennung:</c> bzw. <c>kennung:=</c>, auch in einer noch offenen Phrase (<c>k:"Essen ge</c>).</summary>
    private static SearchCompletionResult? SuggestValues(string text, SearchCaret term, int caret, ISearchCompletionData data)
    {
        var keyEnd = SearchCaretLocator.LettersEnd(text, term.Start);
        if (keyEnd >= text.Length || text[keyEnd] != ':' || caret <= keyEnd || SearchFields.Find(text[term.Start..keyEnd]) is not { } field)
        {
            return null;
        }
        var valueStart = keyEnd + 1 < text.Length && text[keyEnd + 1] == '=' ? keyEnd + 2 : keyEnd + 1;
        if (caret < valueStart || TypedValue(text[valueStart..caret]) is not { } typed)
        {
            return null;
        }
        var items = MatchingValues(field.CompletionValues(data), typed);
        return IsNoOp(items, text[valueStart..term.End]) ? null : new SearchCompletionResult(valueStart, term.End - valueStart, items);
    }

    /// <summary>Getippter Wert ohne öffnendes Anführungszeichen; <c>null</c> bei Regex oder hinter einer geschlossenen Phrase.</summary>
    private static string? TypedValue(string typed) => typed switch
    {
        ['/', ..] => null,
        ['"', .. var rest] => rest.Contains('"') ? null : rest,
        _ => typed,
    };

    /// <summary>Werte, die das Getippte enthalten – die damit beginnen zuerst, sonst in der Reihenfolge der Quelle.</summary>
    private static List<SearchCompletionItem> MatchingValues(IEnumerable<SearchCompletionValue> values, string typed) => values
        .Where(v => v.Value.Length > 0 && !v.Value.Contains('"') && v.Value.Contains(typed, StringComparison.OrdinalIgnoreCase))
        .DistinctBy(v => v.Value, StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(v => v.Value.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
        .Take(MaxValues)
        .Select(v => new SearchCompletionItem(Quoted(v.Value), v.Value, v.Description, v.Color))
        .ToList();

    /// <summary>In Anführungszeichen, wenn der Wert sonst zerfiele (<c>Essen gehen</c>) oder als Regex/genau gelesen würde.</summary>
    private static string Quoted(string value) =>
        value.Any(c => char.IsWhiteSpace(c) || c is '(' or ')' or '|') || value[0] is '/' or '='
            ? $"\"{value}\""
            : value;

    /// <summary>Je Feld die erste passende Kennung; Felder, deren Kennung genau dem Getippten entspricht, zuerst.</summary>
    private static List<SearchCompletionItem> MatchingKeys(string typed) => SearchFields.All
        .Select(field => (Field: field, Key: field.Keys.FirstOrDefault(k => k.StartsWith(typed, StringComparison.OrdinalIgnoreCase))))
        .Where(match => match.Key is not null)
        .OrderByDescending(match => match.Field.Keys.Contains(typed, StringComparer.OrdinalIgnoreCase))
        .Select(match => new SearchCompletionItem(match.Key + ":", match.Field.KeyLabel, match.Field.Description))
        .ToList();

    /// <summary>Ein einziger Vorschlag, der nichts ändern würde (<c>bon:</c> steht schon da), ist keiner.</summary>
    private static bool IsNoOp(List<SearchCompletionItem> items, string existing) =>
        items.Count == 0 || (items.Count == 1 && string.Equals(items[0].InsertText, existing, StringComparison.OrdinalIgnoreCase));
}
