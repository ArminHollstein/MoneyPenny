using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Tests;

public class PriceSeriesTests
{
    private static SecurityPrice Price(string date, decimal price, PriceSource source = PriceSource.Provider) =>
        new() { SecurityId = 1, Date = DateOnly.Parse(date), Price = price, Source = source };

    private static PricePoint Point(string date, decimal price) => new(DateOnly.Parse(date), price);

    [Fact]
    public void Daily_OnePricePerDay_ManualWins_Ascending()
    {
        var daily = PriceSeries.Daily(
        [
            Price("2026-11-19", 101m),
            Price("2026-11-18", 100m),
            Price("2026-11-19", 105m, PriceSource.Manual),
        ]);

        Assert.Equal([Point("2026-11-18", 100m), Point("2026-11-19", 105m)], daily);
    }

    [Fact]
    public void Since_StartsWithLastPriceBeforeTheRange()
    {
        // Am 15.11. (Sonntag) gab es keinen Kurs – Startwert ist der Freitag davor.
        var daily = new[] { Point("2026-11-12", 90m), Point("2026-11-13", 92m), Point("2026-11-16", 95m), Point("2026-11-17", 99m) };

        var points = PriceSeries.Since(daily, new DateOnly(2026, 11, 15));

        Assert.Equal([Point("2026-11-13", 92m), Point("2026-11-16", 95m), Point("2026-11-17", 99m)], points);
    }

    [Fact]
    public void Statistics_ChangeHighAndLow()
    {
        var statistics = PriceSeries.Statistics([Point("2026-01-02", 80m), Point("2026-03-02", 120m), Point("2026-05-04", 70m), Point("2026-11-17", 100m)])!;

        Assert.Equal((20m, 0.25m), (statistics.Change, statistics.ChangePercent));
        Assert.Equal((Point("2026-03-02", 120m), Point("2026-05-04", 70m)), (statistics.High, statistics.Low));
    }

    [Fact]
    public void Previous_IsThePriceBeforeTheLatest()
    {
        var daily = new[] { Point("2026-11-13", 92m), Point("2026-11-16", 95m), Point("2026-11-20", 99m) };

        Assert.Equal(Point("2026-11-16", 95m), PriceSeries.Previous(daily, new DateOnly(2026, 11, 20)));
        Assert.Equal(Point("2026-11-13", 92m), PriceSeries.Previous(daily, new DateOnly(2026, 11, 17)));
        Assert.Null(PriceSeries.Previous(daily, new DateOnly(2026, 11, 14)));
    }
}
