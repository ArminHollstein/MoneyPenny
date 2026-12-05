using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class TransactionTests
{
    private static readonly DateOnly Day = new(2026, 11, 1);

    [Fact]
    public void Create_CreatesSingleSplitWithFullAmountAndCategory()
    {
        var t = Transaction.Create(1, Day, -42.50m, "REWE", "Einkauf", categoryId: 7);

        var split = Assert.Single(t.Splits);
        Assert.Equal(-42.50m, split.Amount);
        Assert.Equal(7, split.CategoryId);
        Assert.Equal(7, t.SingleCategoryId);
        Assert.True(t.IsCategorized);
        Assert.False(t.IsSplit);
    }

    [Fact]
    public void SetAmountAndSplits_AcceptsLinesThatSumUpToAmount()
    {
        var t = Transaction.Create(1, Day, -60m, "dm", "");

        t.SetAmountAndSplits(-60m, [new SplitLine(-45m, 1), new SplitLine(-15m, 2, "Pflege")]);

        Assert.True(t.IsSplit);
        Assert.Null(t.SingleCategoryId);
        Assert.Equal([-45m, -15m], t.Splits.Select(s => s.Amount));
        Assert.Equal("Pflege", t.Splits[1].Note);
    }

    [Fact]
    public void SetAmountAndSplits_AllowsRefundLineWithOppositeSign()
    {
        var t = Transaction.Create(1, Day, -20m, "Getränkemarkt", "");

        t.SetAmountAndSplits(-20m, [new SplitLine(-23.10m, 1), new SplitLine(3.10m, 2, "Pfand")]);

        Assert.Equal(-20m, t.Splits.Sum(s => s.Amount));
    }

    [Fact]
    public void SetAmountAndSplits_RejectsLinesWithWrongSum()
    {
        var t = Transaction.Create(1, Day, -60m, "dm", "");

        var ex = Assert.Throws<DomainException>(() =>
            t.SetAmountAndSplits(-60m, [new SplitLine(-45m, 1), new SplitLine(-10m, 2)]));

        Assert.Contains("-55,00", ex.Message.Replace('.', ','));
        Assert.Single(t.Splits);
    }

    [Fact]
    public void SetAmountAndSplits_RejectsEmptySplitList()
    {
        var t = Transaction.Create(1, Day, -60m, "dm", "");

        Assert.Throws<DomainException>(() => t.SetAmountAndSplits(-60m, []));
    }

    [Fact]
    public void SetAmountAndSplits_ReusesExistingSplitInstances()
    {
        var t = Transaction.Create(1, Day, -60m, "dm", "", 1);
        var original = t.Splits[0];

        t.SetAmountAndSplits(-60m, [new SplitLine(-50m, 1), new SplitLine(-10m, 2)]);
        Assert.Same(original, t.Splits[0]);

        t.SetAmount(-70m, 3);
        Assert.Same(original, Assert.Single(t.Splits));
        Assert.Equal(-70m, original.Amount);
        Assert.Equal(3, original.CategoryId);
    }

    [Fact]
    public void AssignCategory_OnSplitTransaction_Throws()
    {
        var t = Transaction.Create(1, Day, -60m, "dm", "");
        t.SetAmountAndSplits(-60m, [new SplitLine(-50m, 1), new SplitLine(-10m, 2)]);

        Assert.Throws<DomainException>(() => t.AssignCategory(3));
    }

    [Fact]
    public void IsCategorized_IsFalseIfAnySplitLacksCategory()
    {
        var t = Transaction.Create(1, Day, -60m, "dm", "");
        t.SetAmountAndSplits(-60m, [new SplitLine(-50m, 1), new SplitLine(-10m, null)]);

        Assert.False(t.IsCategorized);
    }

    [Theory]
    [InlineData(TransactionKind.Regular, true)]
    [InlineData(TransactionKind.Transfer, false)]
    [InlineData(TransactionKind.SecurityTrade, false)]
    public void CountsAsIncomeOrExpense_OnlyForRegularTransactions(TransactionKind kind, bool expected)
    {
        var t = Transaction.Create(1, Day, 100m, "", "", kind: kind);

        Assert.Equal(expected, t.CountsAsIncomeOrExpense);
    }
}
