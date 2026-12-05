using System.Globalization;

namespace MoneyPenny.App.Infrastructure;

public static class MoneyFormat
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>"1.234,56 €"; mit <paramref name="signed"/> zusätzlich "+" vor positiven Beträgen.</summary>
    public static string Format(decimal amount, bool signed = false)
    {
        var text = amount.ToString("C", Culture);
        return signed && amount > 0 ? "+" + text : text;
    }

    public static string Percent(decimal? value) => value is { } v ? v.ToString("P1", Culture) : "–";
}
