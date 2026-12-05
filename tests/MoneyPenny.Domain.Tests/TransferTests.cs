using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class TransferTests
{
    private static readonly Account Giro = new() { Id = 1, Name = "Girokonto" };
    private static readonly Account Extra = new() { Id = 2, Name = "Extra-Konto" };
    private static readonly DateOnly Day = new(2026, 11, 3);

    [Fact]
    public void Create_ProducesOppositeUncategorizedTransferBookings()
    {
        var transfer = Transfer.Create(Giro, Extra, Day, 500m, "Sparen");

        var outgoing = transfer.OutgoingTransaction!;
        var incoming = transfer.IncomingTransaction!;
        Assert.Equal((1, -500m, TransactionKind.Transfer, "Extra-Konto"), (outgoing.AccountId, outgoing.Amount, outgoing.Kind, outgoing.Counterparty));
        Assert.Equal((2, 500m, TransactionKind.Transfer, "Girokonto"), (incoming.AccountId, incoming.Amount, incoming.Kind, incoming.Counterparty));
        Assert.All([outgoing, incoming], t => Assert.Null(t.SingleCategoryId));
        Assert.All([outgoing, incoming], t => Assert.False(t.CountsAsIncomeOrExpense));
    }

    [Fact]
    public void Create_RejectsSameAccount() =>
        Assert.Throws<DomainException>(() => Transfer.Create(Giro, Giro, Day, 10m, ""));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Create_RejectsNonPositiveAmount(decimal amount) =>
        Assert.Throws<DomainException>(() => Transfer.Create(Giro, Extra, Day, amount, ""));

    [Fact]
    public void Update_ChangesBothSides()
    {
        var transfer = Transfer.Create(Giro, Extra, Day, 500m, "Sparen");

        transfer.Update(Giro, Extra, Day.AddDays(1), 750m, "Mehr sparen");

        Assert.Equal(-750m, transfer.OutgoingTransaction!.Amount);
        Assert.Equal(750m, transfer.IncomingTransaction!.Amount);
        Assert.All([transfer.OutgoingTransaction, transfer.IncomingTransaction], t =>
        {
            Assert.Equal(Day.AddDays(1), t.BookingDate);
            Assert.Equal("Mehr sparen", t.Purpose);
        });
    }

    [Fact]
    public void Update_CanSwapDirection()
    {
        var transfer = Transfer.Create(Giro, Extra, Day, 500m, "");

        transfer.Update(Extra, Giro, Day, 500m, "");

        Assert.Equal((2, "Girokonto"), (transfer.OutgoingTransaction!.AccountId, transfer.OutgoingTransaction.Counterparty));
        Assert.Equal((1, "Extra-Konto"), (transfer.IncomingTransaction!.AccountId, transfer.IncomingTransaction.Counterparty));
    }

    [Fact]
    public void Link_ConvertsExistingBookingsAndClearsCategory()
    {
        var outgoing = Transaction.Create(1, Day, -100m, "ING", "Übertrag", categoryId: 5);
        var incoming = Transaction.Create(2, Day, 100m, "ING", "Übertrag", categoryId: 6);

        var transfer = Transfer.Link(outgoing, incoming);

        Assert.Same(outgoing, transfer.OutgoingTransaction);
        Assert.All([outgoing, incoming], t =>
        {
            Assert.Equal(TransactionKind.Transfer, t.Kind);
            Assert.Null(t.SingleCategoryId);
        });
    }

    [Fact]
    public void Link_RejectsMismatchingAmounts()
    {
        var outgoing = Transaction.Create(1, Day, -100m, "", "");
        var incoming = Transaction.Create(2, Day, 90m, "", "");

        Assert.Throws<DomainException>(() => Transfer.Link(outgoing, incoming));
    }

    [Theory]
    [InlineData(-10_000, true)]
    [InlineData(250, false)]
    public void CreateCounterpart_AddsTheMissingSideAndLinksBoth(decimal amount, bool existingIsOutgoing)
    {
        var existing = Transaction.Create(Giro.Id, Day, amount, "Bank-Gegenseite", "Umbuchung Sparbrief", categoryId: 7);
        existing.ValueDate = Day.AddDays(-2);

        var transfer = Transfer.CreateCounterpart(existing, Giro, Extra);

        var counterpart = existingIsOutgoing ? transfer.IncomingTransaction! : transfer.OutgoingTransaction!;
        Assert.Same(existing, existingIsOutgoing ? transfer.OutgoingTransaction : transfer.IncomingTransaction);
        Assert.Equal((Extra.Id, -amount, Day, Day.AddDays(-2), "Girokonto", "Umbuchung Sparbrief", TransactionKind.Transfer),
            (counterpart.AccountId, counterpart.Amount, counterpart.BookingDate, counterpart.ValueDate, counterpart.Counterparty,
                counterpart.Purpose, counterpart.Kind));
        Assert.Equal(("Bank-Gegenseite", TransactionKind.Transfer), (existing.Counterparty, existing.Kind));
        Assert.Null(existing.SingleCategoryId);
    }

    [Fact]
    public void CreateCounterpart_RejectsSameAccountAndPendingOrTransferBookings()
    {
        Assert.Throws<DomainException>(() => Transfer.CreateCounterpart(Transaction.Create(Giro.Id, Day, -5m, "", ""), Giro, Giro));

        var pending = Transaction.Create(Giro.Id, Day, -5m, "", "");
        pending.MarkPending();
        Assert.Throws<DomainException>(() => Transfer.CreateCounterpart(pending, Giro, Extra));

        var transfer = Transaction.Create(Giro.Id, Day, -5m, "", "", kind: TransactionKind.Transfer);
        Assert.Throws<DomainException>(() => Transfer.CreateCounterpart(transfer, Giro, Extra));
    }
}
