namespace MoneyPenny.Domain.Common;

public enum RecurrenceInterval
{
    Weekly,
    Monthly,
    Quarterly,
    HalfYearly,
    Yearly,
}

public static class RecurrenceIntervalExtensions
{
    public static DateOnly AddTo(this RecurrenceInterval interval, DateOnly date) => interval switch
    {
        RecurrenceInterval.Weekly => date.AddDays(7),
        RecurrenceInterval.Monthly => date.AddMonths(1),
        RecurrenceInterval.Quarterly => date.AddMonths(3),
        RecurrenceInterval.HalfYearly => date.AddMonths(6),
        RecurrenceInterval.Yearly => date.AddYears(1),
        _ => throw new ArgumentOutOfRangeException(nameof(interval), interval, null),
    };
}
