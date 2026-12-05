using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Tests;

public class PositionGroupTests
{
    private static PositionView Position(decimal quantity, decimal costBasis, decimal? price) =>
        new(new Security { Name = "Test", Isin = "IE00B4L5Y983" }, new PositionState(1, quantity, costBasis, 0, 0, 0, 0), price, price is null ? null : new DateOnly(2026, 11, 20));

    [Fact]
    public void Of_SumsValueCostAndGain()
    {
        var group = PositionGroup.Of([Position(10, 800, 100), Position(5, 500, 90)]);

        Assert.Equal(2, group.Count);
        Assert.Equal(1450m, group.MarketValue);
        Assert.Equal(1300m, group.CostBasis);
        Assert.Equal(150m, group.UnrealizedGain);
        Assert.Equal(150m / 1300m, group.UnrealizedGainPercent);
    }

    [Fact]
    public void Of_ValuesPositionWithoutPriceAtCostAndLeavesItOutOfGain()
    {
        var group = PositionGroup.Of([Position(10, 800, 100), Position(5, 500, null)]);

        Assert.Equal(1500m, group.MarketValue);
        Assert.Equal(200m, group.UnrealizedGain);
    }

    [Fact]
    public void Of_EmptyGroupHasNoPercent()
    {
        var group = PositionGroup.Of([]);

        Assert.Equal(0, group.Count);
        Assert.Null(group.UnrealizedGainPercent);
    }

    [Fact]
    public void ShareOf_IsNullWithoutPositiveDepotValue()
    {
        var group = PositionGroup.Of([Position(10, 800, 100)]);

        Assert.Equal(0.25m, group.ShareOf(4000m));
        Assert.Null(group.ShareOf(0m));
    }
}
