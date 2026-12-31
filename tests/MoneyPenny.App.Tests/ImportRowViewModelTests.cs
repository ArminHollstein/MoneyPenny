using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Importing;

namespace MoneyPenny.App.Tests;

public class ImportRowViewModelTests
{
    private static readonly DateOnly Day = new(2026, 11, 30);
    private static readonly CategoryOption NoCategory = new(null, "", "", 0, null, null);

    private static ImportRowViewModel Row(decimal amount, TransferSuggestion? transfer = null, CounterpartSuggestion? counterpart = null,
        PendingSuggestion? pending = null) =>
        new(new ImportPreviewRow(0, 2, ImportRowStatus.New, null, Day, Day, amount, "Muster", "Zweck", null, null, null, "h", 5, null, transfer)
        {
            Counterpart = counterpart,
            Pending = pending,
        }, NoCategory, () => { });

    [Theory]
    [InlineData(-10_000, "Umbuchung an Sparbrief, Gegenbuchung wird angelegt")]
    [InlineData(500, "Umbuchung von Sparbrief, Gegenbuchung wird angelegt")]
    public void Counterpart_IsPreselectedAndNamedWithDirection(decimal amount, string text)
    {
        var row = Row(amount, counterpart: new CounterpartSuggestion(2, "Sparbrief"));

        Assert.True(row.HasTransfer);
        Assert.True(row.LinkTransfer);
        Assert.False(row.ShowCategory);
        Assert.Equal(text, row.TransferText);
        Assert.Contains("angelegt", row.TransferToolTip);

        var decision = row.ToDecision();
        Assert.True(decision.LinkTransfer);
        Assert.Null(decision.CategoryId);
    }

    [Fact]
    public void ExistingCounterBooking_KeepsItsText()
    {
        var row = Row(-50m, transfer: new TransferSuggestion(100, 3, "Tagesgeld", Day));

        Assert.Equal("Umbuchung mit Tagesgeld (30.11.)", row.TransferText);
        Assert.DoesNotContain("angelegt", row.TransferToolTip);
    }

    [Fact]
    public void UncheckedCounterpart_ImportsWithCategory()
    {
        var row = Row(-50m, counterpart: new CounterpartSuggestion(2, "Sparbrief"));
        row.LinkTransfer = false;

        Assert.True(row.ShowCategory);
        Assert.False(row.ToDecision().LinkTransfer);
    }

    [Fact]
    public void PunctualPending_IsPreselected()
    {
        var row = Row(-20m, pending: new PendingSuggestion(7, Day.AddDays(-2), -20m, "Muster", 0));

        Assert.True(row.BookPending);
        Assert.Equal("Bucht Vormerkung", row.StatusText);
        Assert.StartsWith("Bucht Vormerkung „Muster“ vom 28.11.", row.PendingText);
    }

    [Fact]
    public void LatePending_IsOfferedWithoutCheckmark()
    {
        var row = Row(-1200m, pending: new PendingSuggestion(7, Day.AddDays(-17), -1200m, "Muster", 0, IsLate: true));

        Assert.True(row.HasPending);
        Assert.False(row.BookPending);
        Assert.Equal("Neu", row.StatusText);
        Assert.Contains("vermutlich", row.PendingText);
        Assert.Contains("17 Tage später", row.PendingText);
        Assert.Contains("17 Tage nach der Vormerkung", row.Hint);
        Assert.False(row.ToDecision().BookPending);

        row.BookPending = true;

        Assert.Equal("Bucht Vormerkung", row.StatusText);
        Assert.True(row.ToDecision().BookPending);
    }

    [Fact]
    public void PendingWithTransfer_SaysTheCategoryIsDropped()
    {
        var row = Row(-1200m, counterpart: new CounterpartSuggestion(2, "Vorsorge"),
            pending: new PendingSuggestion(7, Day.AddDays(-2), -1200m, "Muster", 0));

        Assert.True(row.BookPending);
        Assert.True(row.LinkTransfer);
        Assert.False(row.ShowCategory);
        Assert.Contains("zur Umbuchung", row.Hint);

        row.LinkTransfer = false;

        Assert.Contains("Kategorie, Aufteilung", row.Hint);
    }
}
