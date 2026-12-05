using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class CashflowCalculatorTests
{
    [Fact]
    public void Summarize_UsesCategoryDirection()
    {
        var summary = CashflowCalculator.Summarize(
        [
            new CashflowItem(3000m, CategoryDirection.Income),
            new CashflowItem(-1200m, CategoryDirection.Expense),
            new CashflowItem(-300m, CategoryDirection.Expense),
        ]);

        Assert.Equal(3000m, summary.Income);
        Assert.Equal(1500m, summary.Expenses);
        Assert.Equal(1500m, summary.Balance);
        Assert.Equal(0.5m, summary.SavingsRate);
    }

    [Fact]
    public void Summarize_RefundInExpenseCategoryReducesExpenses()
    {
        var summary = CashflowCalculator.Summarize(
        [
            new CashflowItem(-100m, CategoryDirection.Expense),
            new CashflowItem(40m, CategoryDirection.Expense),
        ]);

        Assert.Equal(0m, summary.Income);
        Assert.Equal(60m, summary.Expenses);
    }

    [Fact]
    public void Summarize_UncategorizedFallsBackToSign()
    {
        var summary = CashflowCalculator.Summarize([new CashflowItem(50m, null), new CashflowItem(-20m, null)]);

        Assert.Equal((50m, 20m), (summary.Income, summary.Expenses));
    }

    [Fact]
    public void SavingsRate_IsNullWithoutIncome()
    {
        Assert.Null(CashflowCalculator.Summarize([new CashflowItem(-20m, CategoryDirection.Expense)]).SavingsRate);
    }
}
