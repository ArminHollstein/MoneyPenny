using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Importing;

namespace MoneyPenny.App.Tests;

public class ImportRowViewModelTests
{
    private static readonly DateOnly Day = new(2026, 11, 30);
    private static readonly CategoryOption NoCategory = new(null, "", "", 0, null, null);

    private static ImportRowViewModel Row(decimal amount, TransferSuggestion? transfer = null, CounterpartSuggestion? counterpart = null) =>
        new(new ImportPreviewRow(0, 2, ImportRowStatus.New, null, Day, Day, amount, "Muster", "Zweck", null, null, null, "h", 5, null, transfer)
        {
            Counterpart = counterpart,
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
}
