using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.Tests;

public class PeriodLabelTests
{
    [Theory]
    [InlineData(TimeGranularity.Day, 2026, 12, 5, "05.12.")]
    [InlineData(TimeGranularity.Week, 2026, 11, 30, "KW 49/26")]
    [InlineData(TimeGranularity.Week, 2027, 1, 1, "KW 53/26")] // 01.01.2027 gehört zur letzten ISO-Woche 2026
    [InlineData(TimeGranularity.Month, 2026, 12, 1, "Dez 26")]
    [InlineData(TimeGranularity.Quarter, 2026, 10, 1, "Q4 26")]
    [InlineData(TimeGranularity.HalfYear, 2026, 1, 1, "H1 26")]
    [InlineData(TimeGranularity.Year, 2026, 1, 1, "2026")]
    public void Label_DependsOnGranularity(TimeGranularity granularity, int year, int month, int day, string expected)
    {
        Assert.Equal(expected, Charts.PeriodLabel(new DateOnly(year, month, day), granularity));
    }
}
