using MoneyPenny.Application.Importing;

namespace MoneyPenny.Application.Tests;

public class StatementFileNameTests
{
    [Theory]
    [InlineData("20260725_Umsatzanzeige_DE89370400440532013000.csv", "DE89370400440532013000")]
    [InlineData(@"C:\Downloads\20260725_Umsatzanzeige_de89370400440532013000.CSV", "DE89370400440532013000")]
    [InlineData("20260725_Umsatzanzeige_DE111111111111111111111.csv", "DE111111111111111111111")]
    public void IbanCandidates_FindsIbanInIngFileName(string fileName, string expected)
    {
        Assert.Equal([expected], StatementFileName.IbanCandidates(fileName));
    }

    [Theory]
    [InlineData("20260725_Umsatzanzeige.csv")]
    [InlineData("Kontoauszug_2026.csv")]
    [InlineData(null)]
    public void IbanCandidates_IgnoresNamesWithoutIban(string? fileName)
    {
        Assert.Empty(StatementFileName.IbanCandidates(fileName));
    }
}
