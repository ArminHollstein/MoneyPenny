using ModelContextProtocol;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Zeitraum einer Auswertung; ohne Angaben die letzten zwölf Kalendermonate einschließlich des laufenden.</summary>
internal readonly record struct ReportPeriod(DateOnly From, DateOnly To)
{
    private const int DefaultMonths = 12;
    private const int MaxYears = 10;

    /// <exception cref="McpException">from nach to oder Zeitraum zu lang.</exception>
    public static ReportPeriod Resolve(DateOnly? from, DateOnly? to, TimeProvider time)
    {
        var end = to ?? DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        var start = from ?? end.FirstOfMonth().AddMonths(1 - DefaultMonths);
        if (start > end)
        {
            throw new McpException($"from ({start:yyyy-MM-dd}) liegt nach to ({end:yyyy-MM-dd}).");
        }
        if (start.AddYears(MaxYears) <= end)
        {
            throw new McpException($"Der Zeitraum darf höchstens {MaxYears} Jahre umfassen.");
        }
        return new ReportPeriod(start, end);
    }
}
