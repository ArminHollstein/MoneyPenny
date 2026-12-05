using System.Globalization;
using System.Text.RegularExpressions;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>
/// Datumsangaben der Suche: Tag (<c>7.10.2026</c>, <c>2026-10-07</c>), Monat (<c>10.2026</c>, <c>2026-10</c>) und Jahr
/// (<c>2026</c>), dazu Bereiche (<c>1.10.2026..15.10.2026</c>) und Vergleiche (<c>&gt;1.10.2026</c>, <c>&lt;=2026</c>).
/// Jede Angabe steht für ihren ganzen Zeitraum – „10.2026“ ist der Oktober.
/// </summary>
internal static class SearchDates
{
    private static readonly Regex Day = new(@"^(\d{1,2})\.(\d{1,2})\.(\d{4})$", RegexOptions.CultureInvariant);
    private static readonly Regex Month = new(@"^(\d{1,2})\.(\d{4})$", RegexOptions.CultureInvariant);
    private static readonly Regex Year = new(@"^(\d{4})$", RegexOptions.CultureInvariant);
    private static readonly Regex IsoDay = new(@"^(\d{4})-(\d{1,2})-(\d{1,2})$", RegexOptions.CultureInvariant);
    private static readonly Regex IsoMonth = new(@"^(\d{4})-(\d{1,2})$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Liest Tag, Monat oder Jahr als Zeitraum. <paramref name="allowBareYear"/> <c>false</c> für Begriffe ohne Kennung:
    /// „2026“ ist dort eher ein Betrag oder Text als ein Jahr.
    /// </summary>
    public static bool TryParseUnit(string text, bool allowBareYear, out DateOnly from, out DateOnly to)
    {
        from = to = default;
        text = text.Trim();
        try
        {
            if (Match(Day, text) is { } d)
            {
                from = to = new DateOnly(d[2], d[1], d[0]);
            }
            else if (Match(IsoDay, text) is { } i)
            {
                from = to = new DateOnly(i[0], i[1], i[2]);
            }
            else if ((Match(Month, text) ?? MatchSwapped(IsoMonth, text)) is { } m)
            {
                (from, to) = MonthRange(m[1], m[0]);
            }
            else if (allowBareYear && Match(Year, text) is { } y)
            {
                (from, to) = (new DateOnly(y[0], 1, 1), new DateOnly(y[0], 12, 31));
            }
            else
            {
                return false;
            }
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>Liest eine Angabe mit Bereich oder Vergleich; <c>null</c>, wenn sie nicht lesbar ist. Fehlende Grenze = offen.</summary>
    public static (DateOnly? From, DateOnly? To)? ParseExpression(string value)
    {
        value = value.Trim();
        var range = value.Split("..");
        if (range.Length == 2)
        {
            return TryParseUnit(range[0], true, out var aFrom, out var aTo) && TryParseUnit(range[1], true, out var bFrom, out var bTo)
                ? (Min(aFrom, bFrom), Max(aTo, bTo))
                : null;
        }

        foreach (var (op, apply) in Comparisons)
        {
            if (value.StartsWith(op, StringComparison.Ordinal))
            {
                return TryParseUnit(value[op.Length..], true, out var from, out var to) ? apply(from, to) : null;
            }
        }
        return TryParseUnit(value, true, out var f, out var t) ? (f, t) : null;
    }

    // Längere Operatoren zuerst, sonst gewinnt „>“ vor „>=“.
    private static readonly (string Op, Func<DateOnly, DateOnly, (DateOnly?, DateOnly?)> Apply)[] Comparisons =
    [
        (">=", (from, _) => (from, null)),
        ("<=", (_, to) => (null, to)),
        (">", (_, to) => (to.AddDays(1), null)),
        ("<", (from, _) => (null, from.AddDays(-1))),
    ];

    private static (DateOnly, DateOnly) MonthRange(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return (first, first.AddMonths(1).AddDays(-1));
    }

    private static int[]? Match(Regex regex, string text) =>
        regex.Match(text) is { Success: true } m
            ? m.Groups.Cast<Group>().Skip(1).Select(g => int.Parse(g.Value, CultureInfo.InvariantCulture)).ToArray()
            : null;

    /// <summary>ISO-Monat „2026-10“ liefert Jahr, Monat – die Reihenfolge der deutschen Schreibweise („10.2026“) ist umgekehrt.</summary>
    private static int[]? MatchSwapped(Regex regex, string text) => Match(regex, text) is { } g ? [g[1], g[0]] : null;

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}
