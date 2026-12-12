using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class PensionContractDetectorTests
{
    private const int Giro = 1, Riester = 2, Endowment = 3, Savings = 4;
    private const string SavingsIban = "DE02120300000000202051";

    private static readonly Account[] Accounts =
    [
        new() { Id = Giro, Type = AccountType.Checking },
        new() { Id = Riester, Type = AccountType.Riester, ContractNumber = "RV-123 456/7" },
        new() { Id = Endowment, Type = AccountType.EndowmentInsurance, ContractNumber = "9876543" },
        new() { Id = Savings, Type = AccountType.Savings, Iban = SavingsIban, ContractNumber = "55555" },
    ];

    private static readonly PensionContractDetector Detector = new(Accounts);

    [Theory]
    [InlineData("Beitrag Vertrag RV-123 456/7 Riester-Rente")]
    [InlineData("VERTRAGSNR RV1234567 MANDAT M-0815")]
    [InlineData("rv 123456 7")]
    public void ContractNumber_InPurpose_FindsContract_IgnoringSeparatorsAndCase(string purpose) =>
        Assert.Equal(Riester, Detector.FindTarget(Giro, -100m, purpose));

    [Theory]
    [InlineData("Kundennummer 19876543")]
    [InlineData("Referenz 98765432")]
    public void NumberAsPartOfLongerNumber_DoesNotCount(string purpose) =>
        Assert.Null(Detector.FindTarget(Giro, -50m, purpose));

    [Fact]
    public void OnlyOutgoingBookingsFromOtherAccounts_AndOnlyPensionContracts()
    {
        Assert.Null(Detector.FindTarget(Giro, 100m, "Auszahlung RV1234567"));
        Assert.Null(Detector.FindTarget(Riester, -100m, "Beitrag RV1234567"));
        Assert.Null(Detector.FindTarget(Giro, -100m, "Sparrate 55555"));
        Assert.Equal(Endowment, Detector.FindTarget(Giro, -80m, "LV 9876543 Beitrag 12/2026"));
    }

    [Fact]
    public void TwoContractsMentioned_OrNumberTooShort_FindsNothing()
    {
        Assert.Null(Detector.FindTarget(Giro, -180m, "RV1234567 und 9876543"));
        var shortNumber = new PensionContractDetector([new Account { Id = 9, Type = AccountType.Riester, ContractNumber = "12-34" }]);
        Assert.Null(shortNumber.FindTarget(Giro, -10m, "Rechnung 1234"));
    }

    [Fact]
    public void TargetDetector_PrefersIban_ThenContractNumber()
    {
        var detector = new TransferTargetDetector(Accounts);

        Assert.Equal(Savings, detector.FindTarget(Giro, SavingsIban, "Beitrag RV1234567", -100m));
        Assert.Equal(Riester, detector.FindTarget(Giro, null, "Beitrag RV1234567", -100m));
    }
}
