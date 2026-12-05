namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Textsuche über das, was Claude ohnehin sieht – nach der Maskierung, nicht davor. Ohne Regex, Kennungen und Operatoren:
/// Sonst ließe sich ein maskierter Name Buchstabe für Buchstabe erraten („passt <c>z:/^A/</c>?“). Wer „Mustermann“ sucht,
/// findet nichts, weil der Name im sichtbaren Text nicht steht.
/// </summary>
internal static class MaskedTextFilter
{
    private static readonly char[] Separators = [' ', '\t', '\r', '\n'];

    /// <summary>Die Wörter des Suchtexts; leer, wenn nichts gesucht wird.</summary>
    public static IReadOnlyList<string> Terms(string? text) =>
        (text ?? "").Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Alle Wörter müssen vorkommen (UND), ohne Beachtung der Groß-/Kleinschreibung.</summary>
    public static bool Matches(MaskedTransaction transaction, IReadOnlyList<string> terms)
    {
        if (terms.Count == 0)
        {
            return true;
        }

        var visibleText = string.Join(' ',
            [transaction.Counterparty, transaction.Purpose, transaction.Category, transaction.BookingText ?? "", .. transaction.Tags]);
        return terms.All(term => visibleText.Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}
