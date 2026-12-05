using MoneyPenny.Application.Navigation;

namespace MoneyPenny.Application.Tests;

public class NavigationHistoryTests
{
    private sealed class PageA;
    private sealed class PageB;
    private sealed class PageC;

    [Fact]
    public void Visit_AppendsEntryAndMakesItCurrent()
    {
        var history = new NavigationHistory();

        history.Visit(typeof(PageA), "A");
        history.Visit(typeof(PageB), "B");

        Assert.Equal([typeof(PageA), typeof(PageB)], history.Entries.Select(e => e.PageType));
        Assert.Equal("B", history.Current?.Title);
    }

    [Fact]
    public void Visit_SamePageTwiceInARow_ReplacesTitleInsteadOfAddingDuplicate()
    {
        var history = new NavigationHistory();

        history.Visit(typeof(PageA), "Buchungen");
        history.Visit(typeof(PageA), "Buchungen (Lebensmittel)");

        var entry = Assert.Single(history.Entries);
        Assert.Equal("Buchungen (Lebensmittel)", entry.Title);
    }

    [Fact]
    public void Visit_SamePageAfterAnotherPage_IsAllowed()
    {
        var history = new NavigationHistory();

        history.Visit(typeof(PageA), "A");
        history.Visit(typeof(PageB), "B");
        history.Visit(typeof(PageA), "A");

        Assert.Equal(3, history.Entries.Count);
    }

    [Fact]
    public void Visit_BeyondMaximum_DropsOldestEntry()
    {
        var history = new NavigationHistory();

        for (var i = 0; i <= NavigationHistory.MaxEntries; i++)
        {
            history.Visit(i % 2 == 0 ? typeof(PageA) : typeof(PageB), $"Seite {i}");
        }

        Assert.Equal(NavigationHistory.MaxEntries, history.Entries.Count);
        Assert.Equal("Seite 1", history.Entries[0].Title);
        Assert.Equal($"Seite {NavigationHistory.MaxEntries}", history.Current?.Title);
    }

    [Fact]
    public void SaveCurrent_StoresSnapshotOnCurrentEntry()
    {
        var history = new NavigationHistory();
        var snapshot = new object();

        history.Visit(typeof(PageA), "A");
        history.SaveCurrent(snapshot);
        history.Visit(typeof(PageB), "B");

        Assert.Same(snapshot, history.Entries[0].Snapshot);
        Assert.Null(history.Entries[1].Snapshot);
    }

    [Fact]
    public void SaveCurrent_WithoutEntries_DoesNothing()
    {
        var history = new NavigationHistory();

        history.SaveCurrent(new object());

        Assert.Empty(history.Entries);
    }

    [Fact]
    public void JumpTo_ReturnsEntryWithSnapshotAndTrimsEverythingAfter()
    {
        var history = new NavigationHistory();
        var snapshot = new object();
        history.Visit(typeof(PageA), "A");
        history.SaveCurrent(snapshot);
        history.Visit(typeof(PageB), "B");
        history.Visit(typeof(PageC), "C");

        var entry = history.JumpTo(0);

        Assert.Equal(typeof(PageA), entry.PageType);
        Assert.Same(snapshot, entry.Snapshot);
        Assert.Same(entry, Assert.Single(history.Entries));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void JumpTo_InvalidIndex_Throws(int index)
    {
        var history = new NavigationHistory();
        history.Visit(typeof(PageA), "A");
        history.Visit(typeof(PageB), "B");

        Assert.Throws<ArgumentOutOfRangeException>(() => history.JumpTo(index));
    }

    [Fact]
    public void Back_WithSingleEntry_ReturnsNull()
    {
        var history = new NavigationHistory();
        history.Visit(typeof(PageA), "A");

        Assert.False(history.CanGoBack);
        Assert.Null(history.Back());
        Assert.Single(history.Entries);
    }

    [Fact]
    public void Back_ReturnsPreviousEntryAndRemovesCurrent()
    {
        var history = new NavigationHistory();
        history.Visit(typeof(PageA), "A");
        history.Visit(typeof(PageB), "B");

        Assert.True(history.CanGoBack);
        var entry = history.Back();

        Assert.Equal(typeof(PageA), entry?.PageType);
        Assert.Same(entry, history.Current);
        Assert.False(history.CanGoBack);
    }

    [Fact]
    public void Changed_IsRaisedOnVisitJumpAndBack()
    {
        var history = new NavigationHistory();
        var count = 0;
        history.Changed += (_, _) => count++;

        history.Visit(typeof(PageA), "A");
        history.Visit(typeof(PageB), "B");
        history.Visit(typeof(PageC), "C");
        history.Back();
        history.JumpTo(0);

        Assert.Equal(5, count);
    }
}
