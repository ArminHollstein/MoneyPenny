using System.Globalization;

namespace MoneyPenny.Import.Pdf;

/// <summary>
/// Zahlen auf Bankbelegen: "1.234,56", "12,50000", "42,2199", ganzzahlig "12".
/// Ein Punkt ohne Komma gilt nur dann als Tausendertrenner, wenn danach Dreiergruppen folgen ("1.000");
/// sonst als Dezimalpunkt ("12.50000").
/// </summary>
internal static class GermanNumber
{
    public static decimal? Parse(string text)
    {
        var s = text.Trim();
        var negative = s.StartsWith('-') || s.EndsWith('-');
        s = s.Trim('-', '+');

        if (s.Contains(','))
        {
            s = s.Replace(".", "").Replace(',', '.');
        }
        else if (HasThousandsSeparators(s))
        {
            s = s.Replace(".", "");
        }

        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? negative ? -value : value
            : null;
    }

    private static bool HasThousandsSeparators(string s)
    {
        var groups = s.Split('.');
        return groups.Length > 1 && groups.Skip(1).All(g => g.Length == 3);
    }
}
