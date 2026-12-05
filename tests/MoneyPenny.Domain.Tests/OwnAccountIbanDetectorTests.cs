using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class OwnAccountIbanDetectorTests
{
    private const string ExtraIban = "DE89370400440532013000";
    private const string SavingsIban = "DE02120300000000202051";
    private const string DepositIban = "DE02500105170137075030";
    private const int Extra = 1, Savings = 2, Deposit = 3, Cash = 4;

    private static readonly OwnAccountIbanDetector Detector = new([
        new Account { Id = Extra, Iban = ExtraIban },
        new Account { Id = Savings, Iban = SavingsIban },
        new Account { Id = Deposit, Iban = DepositIban },
        new Account { Id = Cash, Iban = null },
    ]);

    [Theory]
    [InlineData(ExtraIban + " an " + SavingsIban)]
    [InlineData(ExtraIban + " AN " + SavingsIban)]
    [InlineData("Umbuchung DE02 1203 0000 0000 2020 51 Sparbrief 1 Jahr")]
    [InlineData("an de02120300000000202051")]
    [InlineData(SavingsIban + ",Sparbrief")]
    public void Purpose_WithOwnIban_FindsTheOtherAccount(string purpose) =>
        Assert.Equal(Savings, Detector.FindTarget(Extra, null, purpose));

    [Fact]
    public void CounterpartyIban_WinsOverPurpose() =>
        Assert.Equal(Deposit, Detector.FindTarget(Extra, "DE02 5001 0517 0137 0750 30", "an " + SavingsIban));

    [Theory]
    [InlineData(ExtraIban)]
    [InlineData("Einkauf Muster Markt")]
    [InlineData("DE91100000000123456789 an Fremdkonto")]
    [InlineData(SavingsIban + "7")]
    [InlineData("X" + SavingsIban)]
    [InlineData(null)]
    public void Purpose_WithoutOtherOwnIban_FindsNothing(string? purpose) =>
        Assert.Null(Detector.FindTarget(Extra, null, purpose));

    [Fact]
    public void TwoDifferentOwnTargets_AreAmbiguous() =>
        Assert.Null(Detector.FindTarget(Extra, null, $"{SavingsIban} und {DepositIban}"));

    [Fact]
    public void CounterpartyIbanOfTheOwnAccount_FallsBackToPurpose() =>
        Assert.Equal(Savings, Detector.FindTarget(Extra, ExtraIban, $"{ExtraIban} an {SavingsIban}"));
}
