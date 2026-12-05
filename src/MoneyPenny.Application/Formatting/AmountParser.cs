using System.Globalization;

namespace MoneyPenny.Application.Formatting;

/// <summary>
/// Liest Beträge in deutscher Schreibweise ("1.234,56", "-12,5 €").
/// Ein einzelner Punkt mit höchstens zwei Nachkommastellen ("12.50") wird als Dezimalpunkt verstanden,
/// weil das beim Abtippen häufiger gemeint ist als ein Tausenderpunkt.
/// </summary>
public static class AmountParser
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static bool TryParse(string? text, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var cleaned = text.Replace("€", "").Replace("EUR", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "").Replace(" ", "").Trim();

        if (LooksLikeDecimalPoint(cleaned))
        {
            return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
        }

        return decimal.TryParse(cleaned, NumberStyles.Number, German, out amount) && HasValidGrouping(cleaned);
    }

    public static decimal? ParseOrNull(string? text) => TryParse(text, out var amount) ? amount : null;

    public static string Format(decimal amount) => amount.ToString("N2", German);

    private static bool LooksLikeDecimalPoint(string text)
    {
        if (text.Contains(',') || text.Count(c => c == '.') != 1)
        {
            return false;
        }
        var decimals = text.Length - text.IndexOf('.') - 1;
        return decimals is 1 or 2;
    }

    /// <summary>Tausenderpunkte müssen in Dreiergruppen stehen, sonst ist es vermutlich ein Tippfehler.</summary>
    private static bool HasValidGrouping(string text)
    {
        var integerPart = text.Split(',')[0].TrimStart('-', '+');
        if (!integerPart.Contains('.'))
        {
            return true;
        }
        var groups = integerPart.Split('.');
        return groups[0].Length is >= 1 and <= 3 && groups.Skip(1).All(g => g.Length == 3);
    }
}
