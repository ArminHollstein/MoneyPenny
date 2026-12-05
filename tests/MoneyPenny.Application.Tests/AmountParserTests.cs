using MoneyPenny.Application.Formatting;

namespace MoneyPenny.Application.Tests;

public class AmountParserTests
{
    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("-12,5", -12.5)]
    [InlineData("12,50 €", 12.5)]
    [InlineData("1 234,56", 1234.56)]
    [InlineData("12.50", 12.5)]
    [InlineData("-7.5", -7.5)]
    [InlineData("1.000", 1000)]
    [InlineData("1.000.000", 1000000)]
    [InlineData("42", 42)]
    [InlineData("EUR 3,10", 3.10)]
    public void TryParse_AcceptsGermanAndCommonFormats(string input, double expected)
    {
        Assert.True(AmountParser.TryParse(input, out var amount));
        Assert.Equal((decimal)expected, amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("12.34.5")]
    [InlineData("1.23,4")]
    public void TryParse_RejectsInvalidInput(string? input)
    {
        Assert.False(AmountParser.TryParse(input, out _));
    }

    [Fact]
    public void Format_UsesGermanSeparators()
    {
        Assert.Equal("-1.234,50", AmountParser.Format(-1234.5m));
    }
}
