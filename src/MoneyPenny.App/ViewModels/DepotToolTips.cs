using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels;

/// <summary>Kennzahlen der Depotkarten als Tabelle für den Tooltip: Wert je Kennzahl, darunter ihre Bedeutung.</summary>
public static class DepotToolTips
{
    /// <summary>IRR, einfache und zeitgewichtete Rendite; die zeitgewichtete nur bei lückenloser Kurshistorie.</summary>
    public static IReadOnlyList<BreakdownRow> Return(decimal? irr, decimal? simpleReturn, TimeWeightedReturnResult? timeWeighted)
    {
        var rows = new List<BreakdownRow>
        {
            new(BreakdownRowKind.Item, "IRR p. a. (geldgewichtet)", MoneyFormat.Percent(irr)),
            new(BreakdownRowKind.Detail, "Berücksichtigt, wann wie viel investiert war."),
            new(BreakdownRowKind.Item, "Einfach (gesamt)", MoneyFormat.Percent(simpleReturn)),
            new(BreakdownRowKind.Detail, "Gesamtgewinn einschließlich Dividenden geteilt durch das eingesetzte Kapital."),
        };
        rows.Add(timeWeighted is null
            ? new(BreakdownRowKind.Item, "Zeitgewichtet (TWR)", "–")
            : new(BreakdownRowKind.Item, timeWeighted.Annualized is null ? "Zeitgewichtet (TWR)" : "Zeitgewichtet (TWR) p. a.",
                Signed(timeWeighted.Annualized ?? timeWeighted.Total)));
        rows.Add(new(BreakdownRowKind.Detail,
            "Nur die Wertentwicklung der Anlagen, unabhängig von Ein- und Auszahlungen – vergleichbar mit einem Index."
            + (timeWeighted is null ? " Fehlt, solange die Kurshistorie Lücken hat." : "")));
        return rows;
    }

    /// <param name="annualTerCosts">Laufende Fondskosten pro Jahr; <c>null</c>, solange keine TER erfasst ist.</param>
    /// <param name="positionsWithoutTer">Fonds, ETFs und ETCs ohne erfasste TER – dann ist die Summe unvollständig.</param>
    public static IReadOnlyList<BreakdownRow> Realized(decimal realizedGain, decimal fees, decimal? annualTerCosts, int positionsWithoutTer)
    {
        var rows = new List<BreakdownRow>
        {
            new(BreakdownRowKind.Item, "Realisiert (Verkäufe)", MoneyFormat.Format(realizedGain, signed: true)),
            new(BreakdownRowKind.Detail, "Erlös minus Gebühren minus anteiligem Einstand der verkauften Stücke."),
            new(BreakdownRowKind.Item, "Gebühren gesamt", MoneyFormat.Format(fees)),
            new(BreakdownRowKind.Detail, "Kauf- und Verkaufsgebühren sowie einzeln gebuchte Gebühren, z. B. eine Depotgebühr."),
        };
        if (annualTerCosts is { } ter)
        {
            rows.Add(new(BreakdownRowKind.Item, "Laufende Kosten (TER) / Jahr", "≈ " + MoneyFormat.Format(ter)));
            rows.Add(new(BreakdownRowKind.Detail,
                "Aktueller Wert der Fonds, ETFs und ETCs mal TER. Steckt im Kurs und wird nicht einzeln abgebucht."));
            if (positionsWithoutTer > 0)
            {
                rows.Add(new(BreakdownRowKind.Note, $"Bei {positionsWithoutTer} Position(en) fehlt die TER – die Summe ist unvollständig."));
            }
        }
        return rows;
    }

    private static string Signed(decimal value) => (value > 0 ? "+" : "") + MoneyFormat.Percent(value);
}
