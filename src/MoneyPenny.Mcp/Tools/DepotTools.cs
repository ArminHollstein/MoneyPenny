using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class DepotTools(DatabaseAccess database, DepotService depots, WealthReportService wealth, TimeProvider time)
{
    [McpServerTool(Name = "depot_positions", Title = "Depots und Positionen", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Listet die Depots mit offenen Positionen (Wertpapiere und Edelmetalle): Name, ISIN, Art, Anlageklasse "
                 + "(Equities, Bonds, RealEstate, Commodities, MoneyMarket, Mixed), Stückzahl, Einstand, letzter Kurs, Marktwert, "
                 + "Gewinn (UnrealizedGain, in Euro und Prozent), TER. Je Depot auch realisierter Gewinn, Dividenden, Gebühren, "
                 + "Steuern und laufende Kosten. Insgesamt zusätzlich Dividenden im Zeitraum, Dividendenprognose für die nächsten "
                 + "zwölf Monate und zeitgewichtete Rendite in Prozent (leer bei lückenhafter Kurshistorie; jährlich erst ab einem "
                 + "Jahr). Bestand und Marktwert gelten für heute, Rendite und Dividenden im Zeitraum für from bis to "
                 + "(Standard: zwölf Monate bis heute). Positionen ohne Kurs sind mit dem Einstand bewertet.")]
    public async Task<DepotOverview> DepotPositions(
        [Description("Depotname; ohne Angabe alle Depots.")] string? depot = null,
        [Description("Erster Tag für Rendite und Dividenden, Format JJJJ-MM-TT.")] DateOnly? from = null,
        [Description("Letzter Tag für Rendite und Dividenden, Format JJJJ-MM-TT; nicht in der Zukunft (Standard: heute).")] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var period = ReportPeriod.Resolve(from, to, time);
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        if (period.To > today)
        {
            throw new McpException($"to ({period.To:yyyy-MM-dd}) liegt in der Zukunft; frühestens bis heute ({today:yyyy-MM-dd}).");
        }
        await database.EnsureOpenAsync(ct);

        var summaries = await depots.GetSummariesAsync(today, includeArchived: false, ct);
        var selected = depot is null ? summaries : [FindDepot(summaries, depot)];

        var report = await wealth.GetDepotReportAsync(period.From, period.To, selected.Count == 1 && depot is not null ? selected[0].Depot.Id : null, today, ct);
        return DepotOverview.Of(period.From, period.To, today, selected, report);
    }

    private static DepotSummary FindDepot(IReadOnlyList<DepotSummary> summaries, string name)
    {
        var matches = summaries.Where(s => string.Equals(s.Depot.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new McpException($"Depot „{name}“ nicht gefunden. Vorhandene Depots: {string.Join(", ", summaries.Select(s => s.Depot.Name))}."),
            _ => throw new McpException($"Der Depotname „{name}“ ist nicht eindeutig."),
        };
    }
}
