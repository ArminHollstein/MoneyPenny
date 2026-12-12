using MoneyPenny.App.ViewModels;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.App.Tests;

public class AccountCardViewModelTests
{
    private static AccountCardViewModel Card(Account account, ReconciliationResult? last = null) =>
        new(new AccountSummary(account, 9650m, last));

    [Fact]
    public void Pension_ShowsContractAndPensionStart_InsteadOfInterest()
    {
        var card = Card(new Account
        {
            Name = "Riester", Type = AccountType.Riester, ContractNumber = "RV-1234567", MaturityDate = new DateOnly(2055, 6, 1),
        });

        Assert.True(card.IsPension);
        Assert.Equal("Vertrag RV-1234567 · Rentenbeginn 01.06.2055", card.Detail);
    }

    [Fact]
    public void Pension_WithoutContractOrStart_HasNoDetail()
    {
        Assert.Null(Card(new Account { Name = "Direktversicherung", Type = AccountType.DirectInsurance }).Detail);
    }

    [Fact]
    public void Pension_NamesLastStatement_InsteadOfReconciliation()
    {
        var card = Card(new Account { Name = "Riester", Type = AccountType.Riester },
            new ReconciliationResult(new DateOnly(2026, 12, 31), 9650m, 9650m));

        Assert.Equal("Standmitteilung vom 31.12.2026", card.ReconciliationText);
    }

    [Fact]
    public void Savings_KeepsInterestAndReconciliationTexts()
    {
        var card = Card(new Account { Name = "Tagesgeld", Type = AccountType.Savings, InterestRate = 2.5m },
            new ReconciliationResult(new DateOnly(2026, 11, 30), 100m, 100m));

        Assert.False(card.IsPension);
        Assert.Equal("2,5 % Zinsen", card.Detail);
        Assert.Equal("Abgeglichen am 30.11.2026", card.ReconciliationText);
    }

    [Theory]
    [InlineData(AccountType.Riester, true)]
    [InlineData(AccountType.EndowmentInsurance, true)]
    [InlineData(AccountType.Checking, false)]
    public void AccountEditor_SwitchesFields_ForPensionContracts(AccountType type, bool pension)
    {
        var editor = new AccountEditorViewModel(null!, null!);
        editor.SelectedType = editor.Types.First(t => t.Value == type);

        Assert.Equal(pension, editor.IsPension);
        Assert.Equal(!pension, editor.ShowIban);
        Assert.Equal(pension ? "Rentenbeginn / Ablauf" : "Fällig am", editor.MaturityLabel);
        Assert.Equal(pension ? "Anbieter (optional)" : "Bank", editor.BankLabel);
    }
}
