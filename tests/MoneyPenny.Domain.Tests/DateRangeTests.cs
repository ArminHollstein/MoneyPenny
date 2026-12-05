using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Tests;

public class DateRangeShiftTests
{
    private static DateRange Range(string from, string to) => new(DateOnly.Parse(from), DateOnly.Parse(to));

    [Theory]
    [InlineData("2026-11-23", "2026-10-01", "2026-10-23")]
    [InlineData("2026-03-31", "2026-02-01", "2026-02-28")]
    [InlineData("2028-03-30", "2028-02-01", "2028-02-29")]
    [InlineData("2026-01-15", "2025-12-01", "2025-12-15")]
    public void PreviousMonthToDate_EndsOnTheSameDay_OrAtTheEndOfAShorterMonth(string today, string from, string to)
    {
        Assert.Equal(Range(from, to), DateRange.PreviousMonthToDate(DateOnly.Parse(today)));
    }

    [Fact]
    public void Shift_Month_GoesToPreviousAndNextMonth_EvenAcrossDifferentLengths()
    {
        var march = Range("2025-03-01", "2025-03-31");

        Assert.Equal(Range("2025-02-01", "2025-02-28"), march.Shift(-1));
        Assert.Equal(Range("2025-04-01", "2025-04-30"), march.Shift(1));
    }

    [Fact]
    public void Shift_February_RespectsLeapYears()
    {
        Assert.Equal(Range("2024-02-01", "2024-02-29"), Range("2024-03-01", "2024-03-31").Shift(-1));
        Assert.Equal(Range("2024-03-01", "2024-03-31"), Range("2024-02-01", "2024-02-29").Shift(1));
    }

    [Fact]
    public void Shift_Year_GoesToPreviousYear()
    {
        Assert.Equal(DateRange.Year(2024), DateRange.Year(2025).Shift(-1));
    }

    [Fact]
    public void Shift_SeveralWholeMonths_MovesByTheirCount()
    {
        Assert.Equal(Range("2024-12-01", "2025-11-30"), Range("2025-12-01", "2026-11-30").Shift(-1));
        Assert.Equal(Range("2025-10-01", "2025-12-31"), Range("2025-07-01", "2025-09-30").Shift(1));
    }

    [Fact]
    public void Shift_FreeRange_MovesByItsNumberOfDays()
    {
        var range = Range("2026-01-05", "2026-01-21"); // 17 Tage

        Assert.Equal(Range("2025-12-19", "2026-01-04"), range.Shift(-1));
        Assert.Equal(Range("2026-01-22", "2026-02-07"), range.Shift(1));
    }

    [Fact]
    public void Shift_RangeEndingMidMonth_IsNotTreatedAsWholeMonths()
    {
        Assert.Equal(Range("2026-01-17", "2026-01-31"), Range("2026-02-01", "2026-02-15").Shift(-1));
    }

    [Fact]
    public void Shift_OpenRange_StaysUnchanged()
    {
        Assert.Equal(DateRange.All, DateRange.All.Shift(-1));
        var openEnd = new DateRange(DateOnly.Parse("2026-01-01"), null);
        Assert.Equal(openEnd, openEnd.Shift(1));
    }
}

public class PeriodShortcutTests
{
    private static readonly DateOnly Today = DateOnly.Parse("2026-11-20");

    private static DateRange Range(string from, string to) => new(DateOnly.Parse(from), DateOnly.Parse(to));

    [Fact]
    public void Standard_ResolvesToWholeMonthsAroundToday()
    {
        var resolved = PeriodShortcuts.Standard(Today).ToDictionary(s => s.Label, s => s.Resolve(Today, DateOnly.Parse("2023-05-14")));

        Assert.Equal(Range("2026-11-01", "2026-11-30"), resolved["Dieser Monat"]);
        Assert.Equal(Range("2026-10-01", "2026-10-31"), resolved["Letzter Monat"]);
        Assert.Equal(Range("2026-01-01", "2026-12-31"), resolved["Dieses Jahr"]);
        Assert.Equal(Range("2025-12-01", "2026-11-30"), resolved["Letzte 12 Monate"]);
        Assert.Equal(Range("2023-12-01", "2026-11-30"), resolved["Letzte 3 Jahre"]);
        Assert.Equal(Range("2025-01-01", "2025-12-31"), resolved["2025"]);
        Assert.Equal(Range("2023-05-01", "2026-11-30"), resolved["Alles"]);
    }

    [Fact]
    public void LastMonth_InJanuary_IsDecemberOfPreviousYear()
    {
        Assert.Equal(Range("2025-12-01", "2025-12-31"), new LastMonthShortcut().Resolve(DateOnly.Parse("2026-01-10"), null));
    }

    [Fact]
    public void All_WithoutBookings_IsTheCurrentMonth()
    {
        Assert.Equal(Range("2026-11-01", "2026-11-30"), new AllShortcut().Resolve(Today, null));
    }

    [Fact]
    public void Matching_FindsShortcutForItsRange_AndNoneForFreeInput()
    {
        var shortcuts = PeriodShortcuts.Standard(Today);

        Assert.IsType<LastMonthShortcut>(PeriodShortcuts.Matching(shortcuts, Range("2026-10-01", "2026-10-31"), Today, null));
        Assert.Null(PeriodShortcuts.Matching(shortcuts, Range("2026-10-01", "2026-10-30"), Today, null));
    }

    [Fact]
    public void Matching_AfterShiftingThisMonthBack_HighlightsLastMonth()
    {
        var shortcuts = PeriodShortcuts.Standard(Today);
        var shifted = new ThisMonthShortcut().Resolve(Today, null).Shift(-1);

        Assert.IsType<LastMonthShortcut>(PeriodShortcuts.Matching(shortcuts, shifted, Today, null));
    }
}
