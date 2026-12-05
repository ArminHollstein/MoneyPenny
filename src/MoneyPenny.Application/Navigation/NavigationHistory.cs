namespace MoneyPenny.Application.Navigation;

/// <summary>Besuchte Seite mit dem Stand, den sie beim Verlassen hatte.</summary>
public sealed record NavigationEntry(Type PageType, string Title, object? Snapshot = null);

/// <summary>
/// Verlauf der zuletzt besuchten Seiten für die Breadcrumb-Leiste. Der letzte Eintrag ist die aktuelle Seite.
/// Ein Sprung zu einem früheren Eintrag kürzt alles dahinter weg, wie im Browser.
/// </summary>
public sealed class NavigationHistory
{
    public const int MaxEntries = 6;

    private readonly List<NavigationEntry> _entries = [];

    public event EventHandler? Changed;

    public IReadOnlyList<NavigationEntry> Entries => _entries;

    public NavigationEntry? Current => _entries.Count > 0 ? _entries[^1] : null;

    public bool CanGoBack => _entries.Count > 1;

    public void Visit(Type pageType, string title)
    {
        if (Current?.PageType == pageType)
        {
            _entries[^1] = Current with { Title = title };
        }
        else
        {
            _entries.Add(new NavigationEntry(pageType, title));
            TrimToMaximum();
        }

        OnChanged();
    }

    public void SaveCurrent(object? snapshot)
    {
        if (Current is { } current)
        {
            _entries[^1] = current with { Snapshot = snapshot };
        }
    }

    public NavigationEntry JumpTo(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _entries.Count);

        _entries.RemoveRange(index + 1, _entries.Count - index - 1);
        OnChanged();
        return _entries[index];
    }

    public NavigationEntry? Back() => CanGoBack ? JumpTo(_entries.Count - 2) : null;

    private void TrimToMaximum()
    {
        if (_entries.Count > MaxEntries)
        {
            _entries.RemoveRange(0, _entries.Count - MaxEntries);
        }
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
