using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>
/// Depotwert gegenüber Einstand im Zeitraum, Veränderung aufgeteilt in eingezahlt und Kursentwicklung, Dividenden je Jahr
/// und Dividendenprognose – für alle Depots oder eines. Dazu ein Sankey-Diagramm, woraus sich der Depotwert zusammensetzt.
/// </summary>
public sealed partial class DepotReportViewModel(WealthReportService reports, DepotFlowService flows, AppSettingsStore settings,
    DialogService dialogs) : PageViewModel(dialogs)
{
    /// <summary>Ausgewerteter Zeitraum, höchstens bis heute.</summary>
    public DateRange? Period { get; set; }

    /// <summary>Nur dieses Depot; <c>null</c> = alle.</summary>
    public int? DepotId { get; set; }

    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    public partial string EmptyText { get; set; } = "";

    [ObservableProperty]
    public partial string EndText { get; set; } = "";

    [ObservableProperty]
    public partial decimal MarketValue { get; set; }

    [ObservableProperty]
    public partial decimal CostBasis { get; set; }

    [ObservableProperty]
    public partial decimal Gain { get; set; }

    [ObservableProperty]
    public partial decimal Change { get; set; }

    [ObservableProperty]
    public partial decimal NetInvested { get; set; }

    [ObservableProperty]
    public partial decimal MarketGain { get; set; }

    /// <summary>Zeitgewichtete Rendite im Zeitraum; leer bei lückenhafter Kurshistorie.</summary>
    [ObservableProperty]
    public partial string? TimeWeightedText { get; set; }

    [ObservableProperty]
    public partial decimal DividendsInPeriod { get; set; }

    [ObservableProperty]
    public partial decimal DividendForecast { get; set; }

    [ObservableProperty]
    public partial bool HasDividends { get; set; }

    [ObservableProperty]
    public partial string HistoryCaption { get; set; } = "";

    [ObservableProperty]
    public partial ISeries[] ValueSeries { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] ValueMonthAxes { get; set; } = [];

    [ObservableProperty]
    public partial ISeries[] DividendSeries { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] DividendYearAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] ValueMoneyAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] DividendMoneyAxes { get; set; } = [];

    /// <summary>Depotwert am Anfang, Käufe, Dividenden und Kursgewinn → Depots → Gebühren, Steuern, Verkäufe und Depotwert am Ende.</summary>
    [ObservableProperty]
    public partial SankeyDiagram? FlowDiagram { get; set; }

    /// <summary>Hinweise zum Depot-Sankey, z. B. Positionen ohne Kurs.</summary>
    [ObservableProperty]
    public partial string? FlowHintsText { get; set; }

    /// <summary>Stufe des Depot-Sankeys: 1 = Depotwert am Ende, 2 = je Wertpapiergruppe, 3 = je Position.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FlowLevelsText))]
    [NotifyCanExecuteChangedFor(nameof(FewerFlowLevelsCommand), nameof(MoreFlowLevelsCommand))]
    public partial int FlowLevels { get; set; } = DepotFlowBuilder.MaxLevels;

    public string FlowLevelsText => $"Ebenen {FlowLevels}/{DepotFlowBuilder.MaxLevels}" + FlowLevels switch
    {
        2 => " · nach Art",
        3 => " · nach Position",
        _ => "",
    };

    private bool CanShowFewerFlowLevels() => FlowLevels > 1;

    private bool CanShowMoreFlowLevels() => FlowLevels < DepotFlowBuilder.MaxLevels;

    [RelayCommand(CanExecute = nameof(CanShowFewerFlowLevels))]
    private Task FewerFlowLevels() => ChangeFlowLevelsAsync(FlowLevels - 1);

    [RelayCommand(CanExecute = nameof(CanShowMoreFlowLevels))]
    private Task MoreFlowLevels() => ChangeFlowLevelsAsync(FlowLevels + 1);

    /// <summary>Die volle Tiefe wird als „alle“ gespeichert, wie im Geldfluss.</summary>
    private Task ChangeFlowLevelsAsync(int levels)
    {
        settings.Current.DepotFlowLevels = levels >= DepotFlowBuilder.MaxLevels ? null : levels;
        settings.Save();
        return Period is { From: { } from, To: { } to } ? RunAsync(() => LoadFlowAsync(from, to)) : Task.CompletedTask;
    }

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }
        var report = await reports.GetDepotReportAsync(from, to, DepotId, DateConversions.Today);
        HasData = report is { History.Count: > 0, Change: not null };
        if (!HasData)
        {
            EmptyText = !report.HasTransactions ? "Noch keine Depot-Transaktionen erfasst."
                : from > DateConversions.Today ? "Der gewählte Zeitraum liegt in der Zukunft."
                : "Im gewählten Zeitraum gibt es keine Depotwerte.";
            return;
        }

        var change = report.Change!;
        EndText = $"Depotwert am {to:dd.MM.yyyy}";
        MarketValue = change.End.MarketValue;
        CostBasis = change.End.CostBasis;
        Gain = change.End.Gain;
        Change = change.Total;
        NetInvested = change.NetInvested;
        MarketGain = change.MarketGain;
        TimeWeightedText = TimeWeightedTexts.Describe(report.TimeWeighted);
        DividendsInPeriod = report.DividendsInPeriod;
        DividendForecast = report.DividendForecast;
        HasDividends = report.Dividends.Count > 0;
        HistoryCaption = (report.IsDaily ? "Je Tag" : "Jeweils zum Monatsende")
                         + ". Für Tage ohne erfassten Kurs gilt der letzte bekannte Kurs, vor dem ersten der Einstand – je mehr Kurse erfasst sind, desto genauer die Kurve.";

        var theme = ChartTheme.Current;
        ValueMoneyAxes = [Charts.MoneyAxis(theme, startAtZero: true)];
        DividendMoneyAxes = [Charts.MoneyAxis(theme, startAtZero: true)];
        ValueMonthAxes = [Charts.DateAxis(report.History.Select(p => p.Date), report.IsDaily, theme)];
        ValueSeries =
        [
            Charts.Line("Depotwert", report.History.Select(p => p.MarketValue), ChartColors.Accent, filled: true),
            Charts.Line("Einstand", report.History.Select(p => p.CostBasis), ChartColors.Neutral, dashed: true),
        ];
        DividendYearAxes = [Charts.LabelAxis(report.Dividends.Select(d => d.Year.ToString()), theme)];
        DividendSeries =
        [
            Charts.StackedColumns("Netto", report.Dividends.Select(d => d.Net), ChartColors.Income),
            Charts.StackedColumns("Steuern", report.Dividends.Select(d => d.Taxes), ChartColors.Fixed),
        ];
        await LoadFlowAsync(from, to);
    }

    private async Task LoadFlowAsync(DateOnly from, DateOnly to)
    {
        FlowLevels = Math.Clamp(settings.Current.DepotFlowLevels ?? DepotFlowBuilder.MaxLevels, 1, DepotFlowBuilder.MaxLevels);
        var flow = await flows.GetAsync(from, to, DepotId, FlowLevels, GroupOf);
        FlowDiagram = SankeyLayout.Arrange(flow.Nodes, flow.Links);
        FlowHintsText = flow.Hints.Count == 0 ? null : string.Join(Environment.NewLine, flow.Hints);
    }

    /// <summary>Gruppe im Depot-Sankey: Wertpapiertyp in der Mehrzahl, Edelmetalle nach Metall (Gold, Silber).</summary>
    private static string GroupOf(Security security) =>
        security.Metal is { } metal ? DisplayNames.Of(metal) : DisplayNames.Plural(security.Type);
}
