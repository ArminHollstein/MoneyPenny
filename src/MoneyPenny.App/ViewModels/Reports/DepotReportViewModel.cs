using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>
/// Depotwert gegenüber Einstand im Zeitraum, Veränderung aufgeteilt in eingezahlt und Kursentwicklung, Dividenden je Jahr
/// und Dividendenprognose – für alle Depots oder eines.
/// </summary>
public sealed partial class DepotReportViewModel(WealthReportService reports, DialogService dialogs) : PageViewModel(dialogs)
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
    }
}
