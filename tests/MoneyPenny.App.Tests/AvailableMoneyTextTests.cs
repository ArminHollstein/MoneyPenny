using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Tests;

public class AvailableMoneyTextTests
{
    private static readonly DateOnly December = new(2026, 12, 1);

    private static AvailableMoney Money(decimal start, decimal income, decimal expenses, decimal setAside = 0, decimal securities = 0,
        decimal? current = null) =>
        new([new(1, "Giro", start, 0), new(2, "Gemeinschaft", 0, 0)], start, income, expenses, setAside, securities,
            current ?? start + income - expenses - setAside - securities);

    [Fact]
    public void Summary_NamesStartAndSpentShare()
    {
        Assert.Equal($"Start {MoneyFormat.Format(2000m)} · {0.03m.ToString("P0", MoneyFormat.Culture)} ausgegeben", AvailableMoneyText.Summary(Money(2000m, 0m, 60m)));
    }

    [Fact]
    public void Summary_WithoutShare_WhenOverdrawn()
    {
        Assert.Equal($"Start {MoneyFormat.Format(-100m)}", AvailableMoneyText.Summary(Money(-100m, 0m, 20m)));
    }

    [Theory]
    [InlineData(1000, 250, 25)]
    [InlineData(1000, 1500, 100)]
    [InlineData(1000, -50, 0)]
    [InlineData(-100, 20, 0)]
    public void SpentPercent_IsClampedForTheBar(int start, int expenses, double percent)
    {
        Assert.Equal(percent, AvailableMoneyText.SpentPercent(Money(start, 0m, expenses)));
    }

    [Fact]
    public void ToolTip_ShowsTheWholeCalculation_AndOnlyNonZeroExtras()
    {
        var text = AvailableMoneyText.ToolTip(Money(2340m, 0m, 67.95m, setAside: 500m), December);

        Assert.Contains("(Giro, Gemeinschaft)", text);
        Assert.Contains($"Start (Ende November): {MoneyFormat.Format(2340m)}", text);
        Assert.Contains($"− zurückgelegt (Umbuchungen auf andere Konten): {MoneyFormat.Format(500m)}", text);
        Assert.Contains($"= jetzt: {MoneyFormat.Format(1772.05m)}", text);
        Assert.DoesNotContain("Wertpapiere", text);
        Assert.DoesNotContain("Abweichung", text);
    }

    [Fact]
    public void ToolTip_NamesDifference_WhenTheCalculationDoesNotAddUp()
    {
        var text = AvailableMoneyText.ToolTip(Money(1000m, 0m, 0m, current: 900m), December);

        Assert.Contains($"Abweichung: {MoneyFormat.Format(100m, signed: true)}", text);
    }
}
