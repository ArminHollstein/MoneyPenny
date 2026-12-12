using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Stand eines Kontos oder Depots am Anfang (Vortag des Zeitraums) und Ende; Kredite sind negativ.</summary>
internal sealed record WealthItem(string Name, string Type, bool IsPension, decimal Start, decimal End, decimal Change)
{
    public const string DepotType = "Depot";

    public static WealthItem From(WealthSeries series) => new(
        series.Name, series.AccountType?.ToString() ?? DepotType, series.AccountType?.IsPension() == true,
        series.Start, series.End, series.End - series.Start);
}

internal sealed record WealthPoint(DateOnly Date, decimal NetWorth);

internal sealed record AssetClassAmount(string AssetClass, decimal Value);

/// <summary>
/// Ergebnis von <c>wealth_report</c>. <see cref="History"/> ist auf <see cref="MaxHistoryPoints"/> Punkte ausgedünnt (erster
/// und letzter bleiben), damit lange Zeiträume oder Tageswerte die Antwort nicht aufblähen. <see cref="PensionValue"/> ist der
/// Endstand der Vorsorgeverträge, in <see cref="EndNetWorth"/> enthalten.
/// </summary>
internal sealed record WealthOverview(
    DateOnly From,
    DateOnly To,
    decimal StartNetWorth,
    decimal EndNetWorth,
    decimal Change,
    decimal? ChangePercent,
    decimal PensionValue,
    IReadOnlyList<WealthItem> Items,
    IReadOnlyList<AssetClassAmount> SecuritiesByAssetClass,
    IReadOnlyList<WealthPoint> History)
{
    public const int MaxHistoryPoints = 36;

    public static WealthOverview Of(DateOnly from, DateOnly to, WealthReport report) => new(
        from,
        to,
        report.StartNetWorth,
        report.EndNetWorth,
        report.Change,
        report.StartNetWorth > 0 ? Math.Round(report.Change / report.StartNetWorth * 100, 1) : null,
        report.Series.Where(s => s.AccountType?.IsPension() == true).Sum(s => s.End),
        report.Series.Select(WealthItem.From).ToList(),
        report.SecuritiesByAssetClass.Select(a => new AssetClassAmount(a.AssetClass.ToString(), a.Value)).ToList(),
        Thin(report));

    private static List<WealthPoint> Thin(WealthReport report)
    {
        var count = report.Dates.Count;
        if (count <= MaxHistoryPoints)
        {
            return report.Dates.Select((date, i) => new WealthPoint(date, report.NetWorth[i])).ToList();
        }

        // Gleichmäßig verteilte Stützstellen einschließlich erstem und letztem Stichtag.
        return Enumerable.Range(0, MaxHistoryPoints)
            .Select(i => (int)Math.Round(i * (count - 1) / (double)(MaxHistoryPoints - 1)))
            .Select(index => new WealthPoint(report.Dates[index], report.NetWorth[index]))
            .ToList();
    }
}
