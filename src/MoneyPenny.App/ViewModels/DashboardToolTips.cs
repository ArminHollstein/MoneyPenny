using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.App.ViewModels;

/// <summary>Rechnungen der Dashboard-Kacheln als Tabelle für den Tooltip (Nettovermögen, Sparquote, Monatsvergleich).</summary>
public static class DashboardToolTips
{
    private const string NotCounted = "Umbuchungen und Wertpapiergeschäfte zählen nicht mit.";

    /// <summary>Vermögen je Kontoart und Depots, abzüglich Kredite – dieselben Zahlen wie die Kachel.</summary>
    /// <param name="includePension">Vorsorgeverträge zählen mit; sonst stehen sie nur als Hinweis darunter.</param>
    public static IReadOnlyList<BreakdownRow> NetWorth(IReadOnlyList<AccountBalance> accounts, IReadOnlyList<DepotBalance> depots,
        bool includePension = true)
    {
        var pension = accounts.Where(a => a.Type.IsPension()).ToList();
        var assets = accounts.Where(a => !a.Type.IsLiability() && (includePension || !a.Type.IsPension())).ToList();
        var loans = accounts.Where(a => a.Type.IsLiability()).ToList();
        var liabilities = -loans.Sum(a => a.Balance);
        var total = assets.Sum(a => a.Balance) + depots.Sum(d => d.MarketValue);

        var rows = new List<BreakdownRow> { new(BreakdownRowKind.Header, "Vermögen") };
        foreach (var group in assets.GroupBy(a => a.Type).OrderBy(g => g.Key))
        {
            rows.Add(new(BreakdownRowKind.Item, Counted(DisplayNames.PluralOf(group.Key), group.Count()), Money(group.Sum(a => a.Balance))));
        }
        if (depots.Count > 0)
        {
            rows.Add(new(BreakdownRowKind.Item, Counted("Depots", depots.Count), Money(depots.Sum(d => d.MarketValue))));
        }
        if (loans.Count > 0)
        {
            rows.Add(new(BreakdownRowKind.Total, "= Vermögen", Money(total)));
            rows.Add(new(BreakdownRowKind.Item, Counted("− Kredite & Darlehen", loans.Count), Money(liabilities)));
        }
        rows.Add(new(BreakdownRowKind.Total, "= Nettovermögen", Money(total - liabilities)));
        if (pension.Count > 0)
        {
            rows.Add(includePension
                ? new(BreakdownRowKind.Item, "davon Altersvorsorge", Money(pension.Sum(a => a.Balance)))
                : new(BreakdownRowKind.Item, "Altersvorsorge, nicht enthalten", Money(pension.Sum(a => a.Balance))));
        }
        rows.Add(new(BreakdownRowKind.Note,
            "Kontostände wie unter „Kontostände“ (mit Vormerkungen), Depots zum letzten Kurs. Archivierte Konten zählen nicht mit."
            + (pension.Count == 0 ? "" : includePension
                ? " Altersvorsorge laut letzter Standmitteilung plus Beiträge, bis zur Rente gebunden."
                : " Ob Altersvorsorge mitzählt, stellst du in den Einstellungen ein.")));
        return rows;
    }

    /// <summary>Einnahmen minus Ausgaben des letzten vollständigen Monats und die Quote daraus.</summary>
    public static IReadOnlyList<BreakdownRow> SavingsRate(CashflowSummary month, string monthName) =>
    [
        new(BreakdownRowKind.Header, $"Letzter vollständiger Monat ({monthName})"),
        new(BreakdownRowKind.Item, "Einnahmen", Money(month.Income)),
        new(BreakdownRowKind.Item, "− Ausgaben", Money(month.Expenses)),
        new(BreakdownRowKind.Total, "= Bilanz", MoneyFormat.Format(month.Balance, signed: true)),
        new(BreakdownRowKind.Item, "Sparquote (Bilanz ÷ Einnahmen)", MoneyFormat.Percent(month.SavingsRate)),
        new(BreakdownRowKind.Note, month.SavingsRate is null
            ? "Ohne Einnahmen gibt es keine Sparquote. " + NotCounted
            : "Der laufende Monat ist noch nicht vorbei und zählt deshalb nicht. " + NotCounted),
    ];

    /// <param name="MonthTotal">Ganzer laufender Monat, auch vorausdatierte Buchungen – die große Zahl der Kachel.</param>
    /// <param name="ToDate">Laufender Monat bis heute.</param>
    /// <param name="Previous">Vormonat bis zum selben Tag.</param>
    public sealed record MonthValues(decimal MonthTotal, decimal ToDate, decimal Previous);

    /// <summary>
    /// Laufender Monat bis heute gegen dieselben Tage des Vormonats, z. B. „1.–5. Dezember“ gegen „1.–5. November“. Weicht der
    /// ganze Monat ab (vorausdatierte Buchungen), steht er als eigene Zeile darüber.
    /// </summary>
    public static IReadOnlyList<BreakdownRow> MonthComparison(string title, MonthValues values, DateRange previousRange, DateOnly today,
        bool higherIsGood)
    {
        var monthName = today.ToString("MMMM", MoneyFormat.Culture);
        var change = values.ToDate - values.Previous;
        var rows = new List<BreakdownRow> { new(BreakdownRowKind.Header, title) };
        if (values.MonthTotal != values.ToDate)
        {
            rows.Add(new(BreakdownRowKind.Item, $"{monthName} gesamt (mit vorausdatierten)", Money(values.MonthTotal)));
        }
        rows.Add(new(BreakdownRowKind.Item, $"1.–{today.Day}. {monthName}", Money(values.ToDate)));
        rows.Add(new(BreakdownRowKind.Item, RangeLabel(previousRange), Money(values.Previous)));
        rows.Add(new(BreakdownRowKind.Total, ChangeLabel(change, values.Previous), MoneyFormat.Format(change, signed: true)));
        var better = higherIsGood ? "mehr" : "weniger";
        rows.Add(new(BreakdownRowKind.Note,
            $"Verglichen wird mit denselben Tagen des Vormonats; {better} ist grün. {NotCounted}"));
        return rows;
    }

    /// <summary>"Veränderung (+12 %)"; ohne Prozent, wenn der Vormonat 0 war.</summary>
    private static string ChangeLabel(decimal change, decimal previous) => previous == 0
        ? "Veränderung"
        : $"Veränderung ({(change > 0 ? "+" : "")}{(change / previous).ToString("P0", MoneyFormat.Culture)})";

    private static string RangeLabel(DateRange range) =>
        $"{range.From!.Value.Day}.–{range.To!.Value.Day}. {range.From.Value.ToString("MMMM", MoneyFormat.Culture)}";

    private static string Counted(string label, int count) => $"{label} ({count})";

    private static string Money(decimal amount) => MoneyFormat.Format(amount);
}
