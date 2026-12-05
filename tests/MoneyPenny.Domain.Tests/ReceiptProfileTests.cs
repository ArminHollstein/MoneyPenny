using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Domain.Tests;

public class ReceiptProfileTests
{
    [Fact]
    public void Create_WritesWordsInComparisonSpelling_WithoutEmptyOrDoubleOnes()
    {
        var profile = ReceiptProfile.Create(" Musterladen ", ["Musterladen", "www.muster-laden.de", "MUSTERLADEN", " "],
            totalLabels: ["Zu bezahlen"], discountLabels: ["Sparpreis ", "Ermäßigt"], noiseLabels: ["Payback"]);

        Assert.Equal("Musterladen", profile.Name);
        Assert.Equal(["MUSTERLADEN", "WWW MUSTER LADEN DE"], profile.Keywords);
        Assert.Equal(["ZU BEZAHLEN"], profile.TotalLabels);
        Assert.Equal(["SPARPREIS", "ERMAESSIGT"], profile.DiscountLabels);
        Assert.Empty(profile.DepositLabels);
        Assert.Equal(["PAYBACK"], profile.NoiseLabels);
        Assert.False(profile.IsBuiltIn);
    }

    [Theory]
    [InlineData("", "MUSTERLADEN")]
    [InlineData("Musterladen", "")]
    [InlineData("Musterladen", "AB")]
    public void Create_NeedsNameAndAUsableKeyword(string name, string keyword)
    {
        Assert.Throws<DomainException>(() => ReceiptProfile.Create(name, [keyword]));
    }

    [Fact]
    public void BuiltInProfiles_CannotBeChanged()
    {
        var lidl = BuiltInReceiptProfiles.All.Single(p => p.Name == "Lidl");

        Assert.True(lidl.IsBuiltIn);
        Assert.Equal(["LIDL"], lidl.Keywords);
        Assert.Equal(["LIDL PLUS"], lidl.DiscountLabels);
        Assert.Throws<DomainException>(() => lidl.Update("Lidl", ["LIDL"]));
    }
}
