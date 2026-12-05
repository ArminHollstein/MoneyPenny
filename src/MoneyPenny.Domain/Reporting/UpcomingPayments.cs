using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Reporting;

public enum UpcomingPaymentKind
{
    /// <summary>Abo, Vertrag, Lastschrift – eine reguläre Ausgabe.</summary>
    Expense,

    /// <summary>Dauerauftrag auf ein eigenes Konto oder Wertpapier-Sparplan.</summary>
    Saving,
}

/// <summary>Ein erwarteter Termin einer regelmäßigen Ausgabe oder Sparrate; <see cref="Amount"/> positiv.</summary>
/// <param name="IsOverdue">Der Termin liegt in diesem Monat vor heute, eine Buchung dazu fehlt noch.</param>
public readonly record struct UpcomingPayment(DateOnly Date, int AccountId, string Counterparty, decimal Amount, bool IsOverdue,
    UpcomingPaymentKind Kind = UpcomingPaymentKind.Expense);

/// <summary>Was bis Monatsende noch abgebucht wird, nach Datum sortiert.</summary>
public sealed record UpcomingPaymentList(IReadOnlyList<UpcomingPayment> Payments)
{
    public static UpcomingPaymentList Empty { get; } = new([]);

    public decimal Total => Payments.Sum(p => p.Amount);
}

/// <summary>
/// Leitet aus erkannten regelmäßigen Zahlungen (<see cref="RecurringDetector"/>) ab, welche Ausgaben und Sparraten im laufenden
/// Monat noch kommen. Einnahmen bleiben außen vor – ein Gehalt am Monatsende ist für den Folgemonat gedacht. Schon gebuchte Zahlungen
/// fallen von selbst heraus: ihr nächster Termin liegt dann nach dem Monat.
/// </summary>
public static class UpcomingPayments
{
    /// <param name="savingTransactionIds">
    /// Buchungen aus Umbuchungen und Wertpapierkäufen (<see cref="RecurringTransferEntries"/>); eine daraus erkannte Zahlung ist
    /// eine <see cref="UpcomingPaymentKind.Saving"/>.
    /// </param>
    public static UpcomingPaymentList UntilMonthEnd(IEnumerable<RecurringPayment> recurring, DateOnly today,
        IReadOnlySet<int>? savingTransactionIds = null)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var payments = recurring
            .Where(r => r.Amount < 0)
            .SelectMany(r => DatesInMonth(r, monthStart, monthEnd)
                .Select(date => new UpcomingPayment(date, r.AccountId, r.Counterparty, -r.Amount, IsOverdue: date < today,
                    KindOf(r, savingTransactionIds))))
            .OrderBy(p => p.Date).ThenByDescending(p => p.Amount)
            .ToList();
        return new UpcomingPaymentList(payments);
    }

    private static UpcomingPaymentKind KindOf(RecurringPayment payment, IReadOnlySet<int>? savingTransactionIds) =>
        savingTransactionIds is not null && payment.TransactionIds.Any(savingTransactionIds.Contains)
            ? UpcomingPaymentKind.Saving
            : UpcomingPaymentKind.Expense;

    /// <summary>
    /// Der nächste Termin, wenn er in den Monat fällt; wöchentliche Zahlungen mit allen Folgeterminen bis Monatsende.
    /// Termine vor Monatsbeginn zählen nicht – die Erkennung beendet solche Zahlungen nach ihrer Kulanzfrist.
    /// </summary>
    private static IEnumerable<DateOnly> DatesInMonth(RecurringPayment payment, DateOnly monthStart, DateOnly monthEnd)
    {
        var range = new DateRange(monthStart, monthEnd);
        if (payment.Interval != RecurrenceInterval.Weekly)
        {
            if (range.Contains(payment.NextDate))
            {
                yield return payment.NextDate;
            }
            yield break;
        }
        for (var date = payment.NextDate; date <= monthEnd; date = date.AddDays(7))
        {
            if (date >= monthStart)
            {
                yield return date;
            }
        }
    }
}
