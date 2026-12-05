using System.ComponentModel;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class BudgetTools(DatabaseAccess database, BudgetService budgets, TimeProvider time)
{
    [McpServerTool(Name = "budget_status", Title = "Budgets", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Zeigt die Monatsbudgets je Kategorie im Vergleich mit den Ausgaben: geplant (Planned), ausgegeben (Actual), "
                 + "Rest (Remaining, negativ bei Überschreitung), Auslastung in Prozent (UsedPercent). Ohne Angaben der laufende "
                 + "Monat. Bei mehreren Monaten ist das Soll die Summe der Monatsbudgets, ein angebrochener Monat zählt anteilig. "
                 + "PlannedToDate ist der bis heute anteilig fällige Teil; IsAheadOfPace heißt, es wurde mehr ausgegeben, als "
                 + "bis heute vorgesehen war, ohne dass das Budget schon überschritten ist. Alle Beträge sind positiv.")]
    public async Task<BudgetOverview> BudgetStatus(
        [Description("Erster Tag, Format JJJJ-MM-TT (Standard: Monatsanfang von to bzw. heute).")] DateOnly? from = null,
        [Description("Letzter Tag, Format JJJJ-MM-TT (Standard: Monatsende des laufenden Monats).")] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        var period = ReportPeriod.Resolve(from ?? (to ?? today).FirstOfMonth(), to ?? today.LastOfMonth(), time);
        await database.EnsureOpenAsync(ct);

        var views = await budgets.GetStatusAsync(period.From, period.To, today, ct);
        return BudgetOverview.Of(period.From, period.To, today, views);
    }
}
