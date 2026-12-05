using System.Text;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels;

/// <summary>Texte zur Hochrechnung bis Monatsende in der Dashboard-Kachel „Verfügbar“.</summary>
public static class UpcomingPaymentsText
{
    /// <summary>Höchstens so viele Zahlungen im Tooltip, die größten zuerst.</summary>
    public const int MaxListed = 10;

    /// <summary>"noch fällig bis 31.12.: 912,99 € (2 Zahlungen) · frei 1.359,06 €"; <c>null</c>, wenn nichts mehr fällig ist.</summary>
    public static string? Summary(UpcomingPaymentList upcoming, decimal currentBalance, DateOnly today)
    {
        if (upcoming.Payments.Count == 0)
        {
            return null;
        }
        var count = upcoming.Payments.Count == 1 ? "1 Zahlung" : $"{upcoming.Payments.Count} Zahlungen";
        return $"noch fällig bis {MonthEnd(today):dd.MM.}: {MoneyFormat.Format(upcoming.Total)} ({count}) · " +
               $"frei {MoneyFormat.Format(currentBalance - upcoming.Total)}";
    }

    /// <summary>Liste für den Tooltip, getrennt nach Ausgaben und Sparraten; leer, wenn nichts mehr fällig ist.</summary>
    public static string ToolTip(UpcomingPaymentList upcoming, DateOnly today)
    {
        if (upcoming.Payments.Count == 0)
        {
            return "";
        }
        var text = new StringBuilder($"Noch fällig bis {MonthEnd(today):dd.MM.}:");
        AppendGroup(text, "Ausgaben (Abos, Verträge, Lastschriften)", upcoming.Payments.Where(p => p.Kind == UpcomingPaymentKind.Expense));
        AppendGroup(text, "Sparraten (Daueraufträge auf eigene Konten, Wertpapier-Sparpläne)",
            upcoming.Payments.Where(p => p.Kind == UpcomingPaymentKind.Saving));
        return text.AppendLine()
            .Append("Frei = Saldo jetzt minus noch fällig. Gehalt und variable Ausgaben wie Lebensmittel sind nicht eingerechnet.")
            .ToString();
    }

    /// <summary>Überschrift mit Summe, darunter die größten Zahlungen zuerst, höchstens <see cref="MaxListed"/>.</summary>
    private static void AppendGroup(StringBuilder text, string title, IEnumerable<UpcomingPayment> group)
    {
        var payments = group.OrderByDescending(p => p.Amount).ThenBy(p => p.Date).ToList();
        if (payments.Count == 0)
        {
            return;
        }
        text.AppendLine().Append($"{title}: {MoneyFormat.Format(payments.Sum(p => p.Amount))}");
        foreach (var payment in payments.Take(MaxListed))
        {
            text.AppendLine().Append($"   {payment.Date:dd.MM.} {payment.Counterparty}: {MoneyFormat.Format(payment.Amount)}");
            if (payment.IsOverdue)
            {
                text.Append(" (überfällig, noch nicht gebucht)");
            }
        }
        if (payments.Count > MaxListed)
        {
            text.AppendLine().Append($"   … und {payments.Count - MaxListed} weitere");
        }
    }

    private static DateOnly MonthEnd(DateOnly today) => new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
}
