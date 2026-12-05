using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Tests;

public class PreciousMetalsTests
{
    [Fact]
    public void PricePerPiece_OneOunceCoin_IsTheOuncePrice()
    {
        Assert.Equal(2500m, PreciousMetals.PricePerPiece(2500m, PreciousMetals.TroyOunceGrams));
    }

    [Theory]
    [InlineData(100, 3110.34768, 10000)]
    [InlineData(1, 31.1034768, 1)]
    [InlineData(1000, 40, 1286.0299)]
    public void PricePerPiece_ConvertsGramsToOunces(decimal grams, decimal pricePerOunce, decimal expected)
    {
        Assert.Equal(expected, PreciousMetals.PricePerPiece(pricePerOunce, grams));
    }

    [Fact]
    public void PricePerPiece_RoundsToFourDecimals()
    {
        // 1 g bei 1.000 €/oz = 32,15074657… €
        Assert.Equal(32.1507m, PreciousMetals.PricePerPiece(1000m, 1m));
    }

    [Fact]
    public void GramsToOunces_HalfOunce()
    {
        Assert.Equal(0.5m, PreciousMetals.GramsToOunces(PreciousMetals.TroyOunceGrams / 2));
    }

    [Theory]
    [InlineData(SecurityType.PreciousMetal, true)]
    [InlineData(SecurityType.Etc, false)]
    [InlineData(SecurityType.Etf, false)]
    public void IsPreciousMetal_OnlyForPhysicalMetal(SecurityType type, bool expected)
    {
        Assert.Equal(expected, new Security { Type = type }.IsPreciousMetal);
    }
}
