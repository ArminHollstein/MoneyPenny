using MoneyPenny.App.Infrastructure;

namespace MoneyPenny.App.ViewModels;

/// <summary>Vergleich eines Werts mit einem Vorzeitraum, z. B. "▲ 12 % ggü. Vormonat".</summary>
public sealed record PeriodComparison(string Text, bool IsGood)
{
    /// <summary>Liefert <c>null</c>, wenn es keinen Vergleichswert gibt.</summary>
    public static PeriodComparison? Of(decimal current, decimal previous, bool higherIsGood, string versus)
    {
        if (previous == 0)
        {
            return null;
        }
        var change = (current - previous) / previous;
        var arrow = change >= 0 ? "▲" : "▼";
        return new PeriodComparison($"{arrow} {Math.Abs(change).ToString("P0", MoneyFormat.Culture)} {versus}",
            change == 0 || (change > 0) == higherIsGood);
    }
}
