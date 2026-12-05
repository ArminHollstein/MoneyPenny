using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Investments;

/// <summary>
/// Wertverlauf einer Wertpapierart (z. B. aller Aktien) in einem Depot. Einmal geladen, liefert sie den Verlauf für jeden
/// Zeitraum ohne erneuten Datenbankzugriff – der Zeitraum lässt sich im Diagramm frei wechseln. Verkaufte Wertpapiere der Art
/// zählen für die Zeit mit, in der sie im Depot lagen.
/// </summary>
public sealed class DepotGroupHistory(IReadOnlyList<SecurityTransaction> transactions, PriceHistory prices)
{
    /// <summary>Erster Kauf bzw. erste Einlieferung der Art – Beginn von „Seit Kauf“; <c>null</c> ohne Transaktionen.</summary>
    public DateOnly? FirstDate => transactions.Count == 0 ? null : transactions.Min(t => t.Date);

    /// <summary>Wert und Einstand zu den Stichtagen im Zeitraum (bis drei Monate täglich, sonst zum Monatsende).</summary>
    public DepotGroupChart Between(DateOnly from, DateOnly to)
    {
        var history = ValuationSchedule.Dates(from, to).Select(date => DepotHistory.ValueAt(transactions, prices, date)).ToList();
        return new DepotGroupChart(
            history,
            ValuationSchedule.IsDaily(from, to),
            history.Count == 0 ? null : DepotHistory.ChangeBetween(transactions, prices, from, to));
    }
}

/// <param name="Change">Veränderung im Zeitraum, aufgeteilt in eingezahltes Geld und Kursentwicklung; <c>null</c> ohne Stichtage.</param>
public sealed record DepotGroupChart(IReadOnlyList<DepotValuePoint> History, bool IsDaily, DepotChange? Change);
