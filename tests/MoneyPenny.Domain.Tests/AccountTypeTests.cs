using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Tests;

public class AccountTypeTests
{
    [Theory]
    [InlineData(AccountType.DirectInsurance)]
    [InlineData(AccountType.Riester)]
    [InlineData(AccountType.EndowmentInsurance)]
    public void PensionTypes_AreSavingsWithMaturity_WithoutRequiredBankOrInterest(AccountType type)
    {
        Assert.Equal((true, true, true, false, false, false),
            (type.IsPension(), type.IsSavings(), type.HasMaturity(), type.RequiresBank(), type.HasInterest(), type.IsLiability()));
    }

    [Theory]
    [InlineData(AccountType.Checking)]
    [InlineData(AccountType.CapitalFormingSavings)]
    [InlineData(AccountType.Loan)]
    public void OtherTypes_AreNoPension(AccountType type)
    {
        Assert.False(type.IsPension());
    }
}
