using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Reports;
using MoneyPenny.Mcp.Resolving;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class WealthTools(DatabaseAccess database, WealthReportService wealth, AccountService accounts, TimeProvider time)
{
    [McpServerTool(Name = "wealth_report", Title = "Vermögen", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Nettovermögen (Konten plus Depots, Kredite negativ) am Anfang und Ende des Zeitraums mit Veränderung, je Konto und "
                 + "Depot die Stände und die Verlaufspunkte des Nettovermögens (höchstens 36). Anfang ist der Vortag von from. "
                 + "Ohne from: zwölf Monate bis to. Wertpapiere des Endstands gibt es zusätzlich nach Anlageklasse (Equities, "
                 + "Bonds, RealEstate, Commodities, MoneyMarket, Mixed). Mit account nur dieses Konto und die darüber "
                 + "abgerechneten Depots. Der Wert eines Depots ist sein Marktwert. Verträge der Altersvorsorge (IsPension) "
                 + "zählen immer zum Nettovermögen, ihr Endstand steht zusätzlich in PensionValue; sie sind bis zur Rente "
                 + "gebunden und wachsen außer durch Beiträge nur mit jeder Standmitteilung des Anbieters (Wertentwicklung).")]
    public async Task<WealthOverview> WealthReport(
        [Description("Erster Tag, Format JJJJ-MM-TT.")] DateOnly? from = null,
        [Description("Letzter Tag, Format JJJJ-MM-TT; nicht in der Zukunft (Standard: heute).")] DateOnly? to = null,
        [Description("Kontoname wie in list_accounts; ohne Angabe alle Konten und Depots.")] string? account = null,
        CancellationToken ct = default)
    {
        var period = ReportPeriod.Resolve(from, to, time);
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        if (period.To > today)
        {
            throw new McpException($"to ({period.To:yyyy-MM-dd}) liegt in der Zukunft; frühestens bis heute ({today:yyyy-MM-dd}).");
        }
        await database.EnsureOpenAsync(ct);

        IReadOnlySet<int>? accountIds = account is null
            ? null
            : new HashSet<int> { AccountResolver.Resolve(await accounts.GetAllAsync(includeArchived: true, ct), account).Id };

        var report = await wealth.GetWealthAsync(period.From, period.To, accountIds, ct);
        return WealthOverview.Of(period.From, period.To, report);
    }
}
