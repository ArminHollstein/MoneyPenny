using System.Globalization;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels;

public enum BreakdownRowKind
{
    /// <summary>Abschnittsüberschrift, fett, mit Abstand nach oben.</summary>
    Header,

    /// <summary>Normale Zeile: Text links, Betrag rechtsbündig.</summary>
    Item,

    /// <summary>Eingerückte Einzelzeile unter einer Summe, z. B. eine fällige Zahlung.</summary>
    SubItem,

    /// <summary>Ergebniszeile, fett.</summary>
    Total,

    /// <summary>Kleiner grauer Hinweis über die ganze Breite.</summary>
    Note,
}

/// <summary>Eine Zeile in Kachel oder Tooltip: Text links, Betrag (schon formatiert) rechts.</summary>
public sealed record BreakdownRow(BreakdownRowKind Kind, string Label, string? Amount = null);

/// <summary>
/// Inhalt der Dashboard-Kachel „Verfügbar“: wenige Wertezeilen in der Kachel, die ganze Rechnung als Tabelle im Tooltip –
/// Saldo seit Monatsbeginn, was bis Monatsende noch fällig ist und die übliche variable Ausgabe.
/// </summary>
public sealed record AvailableTile(
    IReadOnlyList<BreakdownRow> Rows,
    string? SpentText,
    double SpentPercent,
    IReadOnlyList<BreakdownRow> ToolTipRows)
{
    /// <summary>Höchstens so viele Zahlungen je Gruppe im Tooltip, die größten zuerst.</summary>
    public const int MaxListed = 10;

    public static AvailableTile Build(AvailableMoney money, UpcomingPaymentList upcoming, VariableSpendingEstimate? variable, DateOnly today)
    {
        var monthEnd = new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
        var free = money.Current - upcoming.Total;
        var expectedLeft = variable is null ? (decimal?)null : free - variable.ExpectedRest;

        var rows = new List<BreakdownRow> { new(BreakdownRowKind.Item, "Start", Money(money.Start)) };
        if (upcoming.Payments.Count > 0)
        {
            rows.Add(new(BreakdownRowKind.Item, "noch fällig", Money(-upcoming.Total)));
            rows.Add(new(BreakdownRowKind.Total, "frei", Money(free)));
        }
        if (expectedLeft is { } left)
        {
            rows.Add(new(BreakdownRowKind.Item, "voraussichtlich", "≈ " + Money(left)));
        }

        var toolTip = new List<BreakdownRow>();
        AddBalance(toolTip, money, today);
        AddUpcoming(toolTip, upcoming, free, monthEnd);
        if (variable is not null)
        {
            AddVariable(toolTip, variable, expectedLeft!.Value);
        }
        toolTip.Add(new(BreakdownRowKind.Note, "Klick: Auswertungen › Abos & Verträge"));

        return new AvailableTile(rows, SpentTextOf(money), SpentPercentOf(money), toolTip);
    }

    /// <summary>"3 % ausgegeben" – ohne Prozent, wenn Start + Einnahmen nicht positiv sind (überzogen).</summary>
    private static string? SpentTextOf(AvailableMoney money) =>
        money.SpentShare is { } share ? $"{share.ToString("P0", MoneyFormat.Culture)} ausgegeben" : null;

    /// <summary>Anteil für den Fortschrittsbalken, 0–100; überzogen oder nach Erstattungen begrenzt.</summary>
    private static double SpentPercentOf(AvailableMoney money) =>
        money.SpentShare is { } share ? (double)Math.Clamp(share * 100, 0, 100) : 0;

    private static void AddBalance(List<BreakdownRow> rows, AvailableMoney money, DateOnly today)
    {
        var previousMonth = new DateOnly(today.Year, today.Month, 1).AddDays(-1).ToString("MMMM", MoneyFormat.Culture);
        rows.Add(new(BreakdownRowKind.Header, $"Seit Monatsbeginn ({string.Join(", ", money.Accounts.Select(a => a.Name))})"));
        rows.Add(new(BreakdownRowKind.Item, $"Start (Ende {previousMonth})", Money(money.Start)));
        rows.Add(new(BreakdownRowKind.Item, "+ Einnahmen", Money(money.Income)));
        rows.Add(new(BreakdownRowKind.Item, "− Ausgaben", Money(money.Expenses)));
        if (money.SetAside != 0)
        {
            rows.Add(new(BreakdownRowKind.Item, "− zurückgelegt (auf andere Konten)", Money(money.SetAside)));
        }
        if (money.Securities != 0)
        {
            rows.Add(new(BreakdownRowKind.Item, "− Wertpapiere", Money(money.Securities)));
        }
        rows.Add(new(BreakdownRowKind.Total, "= jetzt", Money(money.Current)));
        if (money.Difference != 0)
        {
            rows.Add(new(BreakdownRowKind.Note,
                $"Abweichung {MoneyFormat.Format(money.Difference, signed: true)}: Startsaldo und Buchungen ergeben nicht den heutigen Saldo."));
        }
    }

    private static void AddUpcoming(List<BreakdownRow> rows, UpcomingPaymentList upcoming, decimal free, DateOnly monthEnd)
    {
        if (upcoming.Payments.Count == 0)
        {
            return;
        }
        rows.Add(new(BreakdownRowKind.Header, $"Noch fällig bis {monthEnd:dd.MM.}"));
        AddGroup(rows, "Ausgaben", upcoming.Payments.Where(p => p.Kind == UpcomingPaymentKind.Expense));
        AddGroup(rows, "Sparraten", upcoming.Payments.Where(p => p.Kind == UpcomingPaymentKind.Saving));
        rows.Add(new(BreakdownRowKind.Total, "frei", Money(free)));
    }

    /// <summary>Summe der Gruppe, darunter die größten Zahlungen, höchstens <see cref="MaxListed"/>.</summary>
    private static void AddGroup(List<BreakdownRow> rows, string title, IEnumerable<UpcomingPayment> group)
    {
        var payments = group.OrderByDescending(p => p.Amount).ThenBy(p => p.Date).ToList();
        if (payments.Count == 0)
        {
            return;
        }
        rows.Add(new(BreakdownRowKind.Item, title, Money(payments.Sum(p => p.Amount))));
        foreach (var payment in payments.Take(MaxListed))
        {
            var label = $"{payment.Date:dd.MM.}  {payment.Counterparty}" + (payment.IsOverdue ? " (überfällig)" : "");
            rows.Add(new(BreakdownRowKind.SubItem, label, Money(payment.Amount)));
        }
        if (payments.Count > MaxListed)
        {
            rows.Add(new(BreakdownRowKind.SubItem, $"… und {payments.Count - MaxListed} weitere"));
        }
    }

    private static void AddVariable(List<BreakdownRow> rows, VariableSpendingEstimate estimate, decimal expectedLeft)
    {
        var months = string.Join(" / ", estimate.Months.Select(m => m.Month.ToString("MMM", MoneyFormat.Culture).TrimEnd('.')));
        var amounts = string.Join(" / ", estimate.Months.Select(m => m.Amount.ToString("N0", MoneyFormat.Culture))) + " €";
        rows.Add(new(BreakdownRowKind.Header, "Übliche variable Ausgaben"));
        rows.Add(new(BreakdownRowKind.Item, months, amounts));
        rows.Add(new(BreakdownRowKind.Item, "typisch im Monat (Median)", Money(estimate.TypicalMonth)));
        rows.Add(new(BreakdownRowKind.Item,
            estimate.RemainingDays == 1 ? "für den letzten Tag" : $"für {estimate.RemainingDays.ToString(CultureInfo.InvariantCulture)} Resttage",
            "≈ " + Money(estimate.ExpectedRest)));
        rows.Add(new(BreakdownRowKind.Total, "voraussichtlich übrig", "≈ " + Money(expectedLeft)));
    }

    private static string Money(decimal amount) => MoneyFormat.Format(amount);
}
