using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Kurztext der zeitgewichteten Rendite für Depotkarte und Auswertung.</summary>
public static class TimeWeightedTexts
{
    /// <summary>„zeitgewichtet +6,8 % p. a.“ ab einem Jahr, sonst „zeitgewichtet +2,1 %“; <c>null</c> ohne Ergebnis.</summary>
    public static string? Describe(TimeWeightedReturnResult? result) => result switch
    {
        null => null,
        { Annualized: { } perYear } => $"zeitgewichtet {Signed(perYear)} p. a.",
        _ => $"zeitgewichtet {Signed(result.Total)}",
    };

    private static string Signed(decimal value) => (value > 0 ? "+" : "") + MoneyFormat.Percent(value);
}
