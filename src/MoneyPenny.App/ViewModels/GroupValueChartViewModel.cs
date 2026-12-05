using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels;

/// <summary>
/// Wertverlauf einer Positionsgruppe (z. B. aller Aktien) im Depot: Marktwert gegenüber Einstand im gewählten Zeitraum, dazu
/// die Veränderung aufgeteilt in eingezahltes Geld und Kursentwicklung – wie unter Auswertungen → Depots, nur für eine Art.
/// </summary>
public sealed partial class GroupValueChartViewModel : ObservableObject
{
    private DepotGroupHistory? _history;

    public GroupValueChartViewModel()
    {
        var shortcuts = PeriodShortcuts.ForPriceChart();
        Period = new DateRangeFilterViewModel(shortcuts[2], shortcuts);
        Period.Changed += Refresh;
    }

    /// <summary>Zeitraum des Verlaufs; „Seit Kauf“ beginnt beim ersten Kauf eines Wertpapiers dieser Art.</summary>
    public DateRangeFilterViewModel Period { get; }

    /// <summary>Angezeigte Art; <c>null</c>, solange kein Gruppenverlauf offen ist.</summary>
    public SecurityType? Type { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGroup))]
    public partial string? Title { get; set; }

    public bool HasGroup => Title is not null;

    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    public partial string? Hint { get; set; }

    [ObservableProperty]
    public partial string ValueText { get; set; } = "";

    [ObservableProperty]
    public partial string ValueDateText { get; set; } = "";

    [ObservableProperty]
    public partial decimal Change { get; set; }

    [ObservableProperty]
    public partial string ChangeText { get; set; } = "";

    [ObservableProperty]
    public partial string ChangeDetailText { get; set; } = "";

    [ObservableProperty]
    public partial decimal Gain { get; set; }

    [ObservableProperty]
    public partial string GainText { get; set; } = "";

    [ObservableProperty]
    public partial string GainDetailText { get; set; } = "";

    [ObservableProperty]
    public partial string ShareText { get; set; } = "";

    [ObservableProperty]
    public partial string Caption { get; set; } = "";

    [ObservableProperty]
    public partial ISeries[] Series { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] XAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] YAxes { get; set; } = [];

    [ObservableProperty]
    public partial ChartTheme Theme { get; set; } = ChartTheme.Current;

    /// <param name="share">Heutiger Anteil der Art am Depotwert, wie in der Gruppenzeile.</param>
    public void Show(SecurityType type, DepotGroupHistory history, decimal? share)
    {
        Type = type;
        _history = history;
        Title = $"Wertverlauf {DisplayNames.Plural(type)}";
        ShareText = MoneyFormat.Percent(share);
        Period.Refresh(history.FirstDate);
        Refresh();
    }

    public void Clear()
    {
        Type = null;
        _history = null;
        Title = null;
        HasData = false;
        Hint = null;
        Series = [];
    }

    private void Refresh()
    {
        var chart = _history is not null && Period.Range is { From: { } from, To: { } to } ? _history.Between(from, to) : null;
        HasData = chart is { Change: not null } && chart.History.Any(p => p.MarketValue != 0 || p.CostBasis != 0);
        Hint = _history is null || HasData ? null : "Im gewählten Zeitraum lagen keine Wertpapiere dieser Art im Depot.";
        if (!HasData)
        {
            Series = [];
            return;
        }

        var change = chart!.Change!;
        var end = change.End;
        ValueText = MoneyFormat.Format(end.MarketValue);
        ValueDateText = $"Stand {end.Date:dd.MM.yyyy}";
        Change = change.Total;
        ChangeText = MoneyFormat.Format(change.Total, signed: true);
        ChangeDetailText = $"eingezahlt {MoneyFormat.Format(change.NetInvested, signed: true)} · Kurs {MoneyFormat.Format(change.MarketGain, signed: true)}";
        Gain = end.Gain;
        GainText = MoneyFormat.Format(end.Gain, signed: true);
        GainDetailText = end.CostBasis == 0 ? "" : $"{MoneyFormat.Percent(end.Gain / end.CostBasis)} auf {MoneyFormat.Format(end.CostBasis)} Einstand";
        Caption = (chart.IsDaily ? "Je Tag" : "Jeweils zum Monatsende")
                  + ". Für Tage ohne erfassten Kurs gilt der letzte bekannte Kurs, vor dem ersten der Einstand.";
        BuildChart(chart);
    }

    private void BuildChart(DepotGroupChart chart)
    {
        var theme = Theme = ChartTheme.Current;
        XAxes = [Charts.DateAxis(chart.History.Select(p => p.Date), chart.IsDaily, theme)];
        YAxes = [Charts.MoneyAxis(theme, startAtZero: true)];
        Series =
        [
            Charts.Line("Wert", chart.History.Select(p => p.MarketValue), ChartColors.Accent, filled: true),
            Charts.Line("Einstand", chart.History.Select(p => p.CostBasis), ChartColors.Neutral, dashed: true),
        ];
    }
}
