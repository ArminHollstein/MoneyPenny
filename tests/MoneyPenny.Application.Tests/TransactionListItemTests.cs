using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Tests;

public class TransactionListItemTests
{
    private static readonly DateOnly Day = new(2026, 11, 28);
    private static readonly TransactionListItemMapper Mapper = new(new CategoryHierarchy([]));

    [Theory]
    [InlineData(-100, "→ Sparbrief")]
    [InlineData(100, "← Sparbrief")]
    public void CounterpartyDisplay_ShowsDirectionForTransfers(decimal amount, string expected)
    {
        var item = Mapper.Map(Transaction.Create(1, Day, amount, "Sparbrief", "Umbuchung", kind: TransactionKind.Transfer));

        Assert.Equal(expected, item.CounterpartyDisplay);
        Assert.Equal("Sparbrief", item.Counterparty);
    }

    [Fact]
    public void CounterpartyDisplay_IsPlainForRegularBookings()
    {
        var item = Mapper.Map(Transaction.Create(1, Day, -12.5m, "Muster Markt", "Einkauf"));

        Assert.Equal("Muster Markt", item.CounterpartyDisplay);
    }
}
