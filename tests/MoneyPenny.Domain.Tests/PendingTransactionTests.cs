using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class PendingTransactionTests
{
    private static readonly DateOnly Day = new(2026, 11, 20);
    private static readonly ImportBatch Batch = new() { FileName = "Umsatzanzeige.csv" };

    private static Transaction Pending(decimal amount = -23.47m, int? categoryId = 7)
    {
        var t = Transaction.Create(1, Day, amount, "Lidl", "Einkauf", categoryId);
        t.Notes = "Wocheneinkauf";
        t.MarkPending();
        return t;
    }

    private static BankBooking Booking(decimal amount = -23.47m, string counterparty = "LIDL SAGT DANKE", string purpose = "") =>
        new(Day.AddDays(2), Day.AddDays(1), amount, counterparty, "DE89370400440532013000", purpose, "Lastschrift", "hash-1", Batch);

    [Fact]
    public void NewTransaction_IsNotPending()
    {
        Assert.False(Transaction.Create(1, Day, -5m, "Bäcker", "").IsPending);
    }

    [Fact]
    public void MarkPending_IsRejectedForImportedTransaction()
    {
        var t = Transaction.Create(1, Day, -5m, "Bäcker", "");
        t.ImportHash = "abc";

        Assert.Throws<DomainException>(t.MarkPending);
    }

    [Fact]
    public void ConfirmBooked_EndsPendingWithoutBankData()
    {
        var t = Pending();

        t.ConfirmBooked();

        Assert.False(t.IsPending);
        Assert.Null(t.ImportHash);
        Assert.Equal(Day, t.BookingDate);
    }

    [Fact]
    public void MarkBooked_TakesBankDataAndKeepsCategoryAndNotes()
    {
        var t = Pending();

        t.MarkBooked(Booking());

        Assert.False(t.IsPending);
        Assert.Equal(Day.AddDays(2), t.BookingDate);
        Assert.Equal(Day.AddDays(1), t.ValueDate);
        Assert.Equal("LIDL SAGT DANKE", t.Counterparty);
        Assert.Equal("DE89370400440532013000", t.CounterpartyIban);
        Assert.Equal("Lastschrift", t.BookingText);
        Assert.Equal("hash-1", t.ImportHash);
        Assert.Same(Batch, t.ImportBatch);
        Assert.Equal(7, t.SingleCategoryId);
        Assert.Equal("Wocheneinkauf", t.Notes);
    }

    [Fact]
    public void MarkBooked_KeepsEnteredTextsWhenBankTextsAreEmpty()
    {
        var t = Pending();

        t.MarkBooked(Booking(counterparty: " ", purpose: ""));

        Assert.Equal("Lidl", t.Counterparty);
        Assert.Equal("Einkauf", t.Purpose);
    }

    [Fact]
    public void MarkBooked_TakesDifferentAmountForSingleCategory()
    {
        var t = Pending(-40m);

        t.MarkBooked(Booking(-42.10m));

        var split = Assert.Single(t.Splits);
        Assert.Equal(-42.10m, t.Amount);
        Assert.Equal(-42.10m, split.Amount);
        Assert.Equal(7, split.CategoryId);
    }

    [Fact]
    public void MarkBooked_AddsUncategorizedLineForDifferenceOfSplitTransaction()
    {
        var t = Pending(-30m);
        t.SetAmountAndSplits(-30m, [new SplitLine(-20m, 1), new SplitLine(-10m, 2, "Drogerie")]);

        t.MarkBooked(Booking(-31.50m));

        Assert.Equal(-31.50m, t.Amount);
        Assert.Equal([-20m, -10m, -1.50m], t.Splits.Select(s => s.Amount));
        Assert.Equal([1, 2, (int?)null], t.Splits.Select(s => s.CategoryId));
        Assert.Equal(Transaction.PendingDeviationNote, t.Splits[2].Note);
        Assert.False(t.IsCategorized);
    }

    [Fact]
    public void RestorePending_UndoesMarkBookedIncludingSplitsAndLaterTransferLink()
    {
        var t = Pending(-30m);
        t.SetAmountAndSplits(-30m, [new SplitLine(-20m, 1), new SplitLine(-10m, 2, "Drogerie")]);

        var snapshot = t.MarkBooked(Booking(-31.50m));
        t.Kind = TransactionKind.Transfer;
        t.SetAmount(t.Amount, null);
        t.RestorePending(snapshot);

        Assert.True(t.IsPending);
        Assert.Equal((Day, (DateOnly?)null, -30m), (t.BookingDate, t.ValueDate, t.Amount));
        Assert.Equal(("Lidl", "Einkauf", (string?)null, (string?)null), (t.Counterparty, t.Purpose, t.CounterpartyIban, t.BookingText));
        Assert.Equal(TransactionKind.Regular, t.Kind);
        Assert.Equal([-20m, -10m], t.Splits.Select(s => s.Amount));
        Assert.Equal([1, (int?)2], t.Splits.Select(s => s.CategoryId));
        Assert.Equal("Drogerie", t.Splits[1].Note);
        Assert.Null(t.ImportHash);
        Assert.Null(t.ImportBatch);
        Assert.Equal("Wocheneinkauf", t.Notes);
    }

    [Fact]
    public void MarkBooked_IsRejectedWhenNotPending()
    {
        var t = Transaction.Create(1, Day, -5m, "Bäcker", "");

        Assert.Throws<DomainException>(() => t.MarkBooked(Booking()));
    }

    [Fact]
    public void Balance_IncludesPendingUnlessExcluded_AndReconcileAlwaysExcludesThem()
    {
        var account = new Account { Id = 1, OpeningBalance = 100m, OpeningDate = new DateOnly(2026, 1, 1) };
        BalanceEntry[] entries = [new(1, Day, -30m), new(2, Day, -20m, IsPending: true)];

        Assert.Equal(50m, BalanceCalculator.BalanceAt(account, entries));
        Assert.Equal(70m, BalanceCalculator.BalanceAt(account, entries, includePending: false));

        var reconciliation = BalanceCalculator.Reconcile(account, entries, new BalanceCheckpoint { Date = Day, StatementBalance = 70m });
        Assert.True(reconciliation.IsBalanced);
    }
}
