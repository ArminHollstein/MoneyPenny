using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Tests;

public class IbanTests
{
    [Theory]
    [InlineData("DE89 3704 0044 0532 0130 00", "DE89370400440532013000")]
    [InlineData("de89370400440532013000", "DE89370400440532013000")]
    [InlineData("GB82 WEST 1234 5698 7654 32", "GB82WEST12345698765432")]
    public void TryNormalize_AcceptsValidIbans(string input, string expected)
    {
        Assert.True(Iban.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("DE89 3704 0044 0532 0130 01")]
    [InlineData("DE00")]
    [InlineData("1234567890123456")]
    [InlineData("")]
    [InlineData(null)]
    public void TryNormalize_RejectsInvalidIbans(string? input)
    {
        Assert.False(Iban.TryNormalize(input, out _));
    }

    [Fact]
    public void Format_GroupsInBlocksOfFour()
    {
        Assert.Equal("DE89 3704 0044 0532 0130 00", Iban.Format("DE89370400440532013000"));
    }
}
