using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Investments;

public class SavingsPlan : Entity
{
    public int DepotId { get; set; }
    public int SecurityId { get; set; }
    public Security? Security { get; set; }
    public decimal Amount { get; set; }
    public RecurrenceInterval Interval { get; set; } = RecurrenceInterval.Monthly;
    public int DayOfMonth { get; set; } = 1;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Ausführungstermine von <see cref="StartDate"/> bis <paramref name="until"/> (Tag ggf. auf Monatsende gekürzt).</summary>
    public IEnumerable<DateOnly> DueDates(DateOnly until)
    {
        if (!IsActive)
        {
            yield break;
        }
        var last = EndDate is { } end && end < until ? end : until;
        for (var n = 0; ; n++)
        {
            var month = new DateOnly(StartDate.Year, StartDate.Month, 1).AddMonths(n * MonthsPerStep);
            var date = new DateOnly(month.Year, month.Month, Math.Min(DayOfMonth, DateTime.DaysInMonth(month.Year, month.Month)));
            if (date > last)
            {
                yield break;
            }
            if (date >= StartDate)
            {
                yield return date;
            }
        }
    }

    private int MonthsPerStep => Interval switch
    {
        RecurrenceInterval.Quarterly => 3,
        RecurrenceInterval.HalfYearly => 6,
        RecurrenceInterval.Yearly => 12,
        _ => 1,
    };
}

/// <summary>
/// Termin eines Sparplans, an dem laut Nutzer nichts ausgeführt wurde (z. B. ausgesetzt oder Konto nicht gedeckt) –
/// er gilt dann nicht mehr als offen.
/// </summary>
public class SavingsPlanSkip : Entity
{
    public int SavingsPlanId { get; set; }
    public DateOnly DueDate { get; set; }
}

/// <summary>Freistellungsauftrag je Bank und Kalenderjahr.</summary>
public class TaxExemptionOrder : Entity
{
    public int BankId { get; set; }
    public Bank? Bank { get; set; }
    public int Year { get; set; }
    public decimal Amount { get; set; }
}
