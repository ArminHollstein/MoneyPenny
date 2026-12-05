using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Tests;

public class SecurityClassificationTests
{
    [Theory]
    [InlineData("XTRACK. ETC SILBER 80")]
    [InlineData("Muster ETC Gold Zertifikat")]
    public void Guess_EtcInName_IsEtcWithoutDistribution(string name)
    {
        var result = SecurityClassification.Guess(name);

        Assert.Equal(SecurityType.Etc, result.Type);
        Assert.Equal(DistributionPolicy.NotApplicable, result.DistributionPolicy);
    }

    [Fact]
    public void Guess_EtcAsPartOfAWord_IsNotEtc()
    {
        Assert.Equal(SecurityType.Stock, SecurityClassification.Guess("Metcalf Holding AG").Type);
    }

    [Fact]
    public void Guess_Etf_StaysEtf()
    {
        var result = SecurityClassification.Guess("iShsV-MSCI ACWI UCITS ETF Registered Shares USD (Acc)");

        Assert.Equal(SecurityType.Etf, result.Type);
        Assert.Equal(DistributionPolicy.Accumulating, result.DistributionPolicy);
    }
}
