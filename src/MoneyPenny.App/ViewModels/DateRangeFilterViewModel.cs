using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels;

/// <summary>Eintrag der Zeitraum-Auswahl; <see cref="Shortcut"/> ist <c>null</c> für „Benutzerdefiniert“ (Von/Bis von Hand gesetzt).</summary>
public sealed class PeriodShortcutOption(IPeriodShortcut? shortcut)
{
    public IPeriodShortcut? Shortcut { get; } = shortcut;

    public string Label => Shortcut?.Label ?? "Benutzerdefiniert";

    public bool IsCustom => Shortcut is null;
}

/// <summary>Gesicherter Zeitraum; <paramref name="Shortcut"/> ist gesetzt, solange keine Abkürzung von Hand überschrieben wurde.</summary>
public sealed record PeriodSnapshot(IPeriodShortcut? Shortcut, DateRange Range);

/// <summary>
/// Zeitraum-Baustein für alle Seiten: Von/Bis sind die eigentliche Auswahl, Abkürzungen füllen sie nur, ‹ › verschieben
/// den Bereich um seine Länge. Meldet jede gültige Änderung durch den Nutzer über <see cref="Changed"/>.
/// </summary>
public sealed partial class DateRangeFilterViewModel : ObservableObject
{
    private readonly IPeriodShortcut _defaultShortcut;
    private DateOnly? _firstBooking;
    private bool _updating;
    private bool _syncingSelection;

    /// <summary>Zuletzt gewählte Abkürzung, solange Von/Bis nicht anders geändert wurden – wird bei <see cref="Refresh"/> neu berechnet.</summary>
    private IPeriodShortcut? _chosenShortcut;

    /// <param name="defaultShortcut">Startzeitraum und Ziel von <see cref="Reset"/>.</param>
    /// <param name="shortcuts">Angebotene Abkürzungen; ohne Angabe die Standard-Abkürzungen.</param>
    public DateRangeFilterViewModel(IPeriodShortcut defaultShortcut, IEnumerable<IPeriodShortcut>? shortcuts = null)
    {
        _defaultShortcut = defaultShortcut;
        Shortcuts = (shortcuts ?? PeriodShortcuts.Standard(DateConversions.Today)).Select(s => new PeriodShortcutOption(s)).ToList();
        Options = [.. Shortcuts, _customOption];
        SelectedOption = _customOption;
        Choose(_defaultShortcut, notify: false);
    }

    /// <summary>Der Nutzer hat einen gültigen Zeitraum gewählt.</summary>
    public event Action? Changed;

    private readonly PeriodShortcutOption _customOption = new(null);

    public IReadOnlyList<PeriodShortcutOption> Shortcuts { get; }

    /// <summary>Auswahlliste: die Abkürzungen plus „Benutzerdefiniert“ (nur sichtbar, solange es zutrifft).</summary>
    public IReadOnlyList<PeriodShortcutOption> Options { get; }

    /// <summary>Die Abkürzung, die Von/Bis gerade entsprechen, sonst „Benutzerdefiniert“.</summary>
    [ObservableProperty]
    public partial PeriodShortcutOption SelectedOption { get; set; }

    [ObservableProperty]
    public partial DateTime? From { get; set; }

    [ObservableProperty]
    public partial DateTime? To { get; set; }

    /// <summary>Hinweis bei ungültiger Eingabe – sie wird markiert, nicht still korrigiert.</summary>
    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>Gewählter Zeitraum; <c>null</c>, solange die Eingabe ungültig ist.</summary>
    public DateRange? Range => From.ToDateOnly() is { } from && To.ToDateOnly() is { } to && from <= to ? new DateRange(from, to) : null;

    /// <summary>Setzt den Zeitraum ohne <see cref="Changed"/>, z. B. vor einem Sprung von einer anderen Seite.</summary>
    public void Set(DateRange range)
    {
        _chosenShortcut = null;
        Apply(range, notify: false);
    }

    /// <summary>Setzt den Zeitraum einer Abkürzung ohne <see cref="Changed"/>, z. B. „Alles“ für einen Sprung zu bestimmten Buchungen.</summary>
    public void Set(IPeriodShortcut shortcut) => Choose(shortcut, notify: false);

    /// <summary>Zurück zur Standard-Abkürzung der Seite, ohne <see cref="Changed"/>.</summary>
    public void Reset() => Choose(_defaultShortcut, notify: false);

    /// <summary>
    /// Übernimmt das Datum der ersten Buchung (für „Alles“) und rechnet eine aktive Abkürzung neu – nach einem Import oder
    /// an einem neuen Tag ergibt „Alles“ bzw. „Dieser Monat“ dann wieder den passenden Bereich. Ohne <see cref="Changed"/>.
    /// </summary>
    public void Refresh(DateOnly? firstBooking)
    {
        var shortcut = _chosenShortcut ?? SelectedOption.Shortcut;
        _firstBooking = firstBooking;
        if (shortcut is not null)
        {
            Choose(shortcut, notify: false);
        }
        else
        {
            UpdateActiveShortcut();
        }
    }

    /// <summary>Sichert den Zeitraum; <c>null</c>, solange die Eingabe ungültig ist.</summary>
    public PeriodSnapshot? Capture() => Range is { } range ? new PeriodSnapshot(_chosenShortcut, range) : null;

    /// <summary>Stellt einen gesicherten Zeitraum ohne <see cref="Changed"/> wieder her; eine Abkürzung wird neu berechnet.</summary>
    public void Restore(PeriodSnapshot snapshot)
    {
        if (snapshot.Shortcut is { } shortcut)
        {
            Choose(shortcut, notify: false);
        }
        else
        {
            Set(snapshot.Range);
        }
    }

    partial void OnSelectedOptionChanged(PeriodShortcutOption value)
    {
        if (!_syncingSelection && value.Shortcut is { } shortcut)
        {
            Choose(shortcut, notify: true);
        }
    }

    [RelayCommand]
    private void Previous() => ShiftBy(-1);

    [RelayCommand]
    private void Next() => ShiftBy(1);

    private void ShiftBy(int steps)
    {
        if (Range is { } range)
        {
            _chosenShortcut = null;
            Apply(range.Shift(steps), notify: true);
        }
    }

    partial void OnFromChanged(DateTime? value) => OnEdited();
    partial void OnToChanged(DateTime? value) => OnEdited();

    private void OnEdited()
    {
        if (!_updating)
        {
            _chosenShortcut = null;
            Validate(notify: true);
        }
    }

    private void Choose(IPeriodShortcut shortcut, bool notify)
    {
        _chosenShortcut = shortcut;
        Apply(shortcut.Resolve(DateConversions.Today, _firstBooking), notify);
    }

    private void Apply(DateRange range, bool notify)
    {
        _updating = true;
        try
        {
            From = range.From.ToDateTime();
            To = range.To.ToDateTime();
        }
        finally
        {
            _updating = false;
        }
        Validate(notify);
    }

    private void Validate(bool notify)
    {
        Error = From is null || To is null ? "Von und Bis angeben"
            : From > To ? "„Von“ liegt nach „Bis“"
            : null;
        OnPropertyChanged(nameof(Range));
        UpdateActiveShortcut();
        if (notify && Error is null)
        {
            Changed?.Invoke();
        }
    }

    private void UpdateActiveShortcut()
    {
        var active = Range is { } range
            ? _chosenShortcut ?? PeriodShortcuts.Matching(Shortcuts.Select(s => s.Shortcut!), range, DateConversions.Today, _firstBooking)
            : null;
        _syncingSelection = true;
        try
        {
            SelectedOption = Shortcuts.FirstOrDefault(o => o.Label == active?.Label) ?? _customOption;
        }
        finally
        {
            _syncingSelection = false;
        }
    }
}
