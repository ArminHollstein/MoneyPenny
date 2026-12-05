using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Kernel;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>Zeile einer Rangliste mit relativer Balkenlänge (größter Eintrag = 1).</summary>
public sealed record RankingRow(string Name, decimal Amount, int Count, double Share)
{
    public string CountText => Count == 1 ? "1 Buchung" : $"{Count} Buchungen";
}

/// <summary>Einnahmen, Ausgaben, Sparquote, Anlagequote und Fixkosten im gewählten Zeitraum, mit Vorjahresvergleich.</summary>
public sealed partial class CashflowReportViewModel(CashflowReportService reports, AppNavigator navigator, DialogService dialogs) : PageViewModel(dialogs)
{
    private const string VersusPreviousYear = "ggü. Vorjahreszeitraum";

    public DateRange? Period { get; set; }

    /// <summary>Einbezogene Konten; <c>null</c> = alle.</summary>
    public IReadOnlySet<int>? AccountIds { get; set; }

    /// <summary>Das einzelne Konto, wenn genau eines gewählt ist; die Buchungsseite kennt nur „alle“ oder ein Konto.</summary>
    public int? SingleAccountId { get; set; }

    /// <summary>Einteilung der Zeitachse beider Diagramme; „Monat“, bis der Nutzer umschaltet.</summary>
    public IReadOnlyList<Option<TimeGranularity>> Granularities { get; } = DisplayNames.OptionsOf<TimeGranularity>(DisplayNames.Of);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashflowChartTitle))]
    public partial Option<TimeGranularity>? SelectedGranularity { get; set; } = new(TimeGranularity.Month, DisplayNames.Of(TimeGranularity.Month));

    private TimeGranularity Granularity => SelectedGranularity?.Value ?? TimeGranularity.Month;

    public string CashflowChartTitle => $"Einnahmen und Ausgaben pro {DisplayNames.Of(Granularity)}";

    public ObservableCollection<RankingRow> TopPayees { get; } = [];
    public ObservableCollection<RankingRow> TopPayers { get; } = [];

    [ObservableProperty]
    public partial decimal Income { get; set; }

    [ObservableProperty]
    public partial decimal Expenses { get; set; }

    [ObservableProperty]
    public partial decimal Balance { get; set; }

    [ObservableProperty]
    public partial string SavingsRateText { get; set; } = "–";

    /// <summary>Anteil der Einnahmen, der auf Anlagekonten und ins Depot geflossen ist.</summary>
    [ObservableProperty]
    public partial string InvestedRateText { get; set; } = "–";

    /// <summary>Rechnung der Kachel „Überschuss“: Sparquote und was davon wohin angelegt wurde.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BreakdownRow> BalanceToolTip { get; set; } = [];

    [ObservableProperty]
    public partial decimal FixedExpenses { get; set; }

    [ObservableProperty]
    public partial decimal VariableExpenses { get; set; }

    [ObservableProperty]
    public partial string FixedShareText { get; set; } = "–";

    [ObservableProperty]
    public partial decimal AverageExpenses { get; set; }

    [ObservableProperty]
    public partial PeriodComparison? IncomeComparison { get; set; }

    [ObservableProperty]
    public partial PeriodComparison? ExpenseComparison { get; set; }

    [ObservableProperty]
    public partial ISeries[] CashflowSeries { get; set; } = [];

    [ObservableProperty]
    public partial ISeries[] CostSeries { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] CashflowMonthAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] CashflowMoneyAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] CostMonthAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] CostMoneyAxes { get; set; } = [];

    [ObservableProperty]
    public partial bool HasData { get; set; }

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }

        var report = await reports.GetCashflowAsync(from, to, AccountIds);
        Income = report.Total.Income;
        Expenses = report.Total.Expenses;
        Balance = report.Total.Balance;
        SavingsRateText = MoneyFormat.Percent(report.Total.SavingsRate);
        FixedExpenses = report.FixedExpenses;
        VariableExpenses = report.VariableExpenses;
        FixedShareText = MoneyFormat.Percent(report.FixedShare);
        AverageExpenses = report.AverageExpenses;
        IncomeComparison = CompareWithPreviousYear(report.Total.Income, report.PreviousYear?.Income, higherIsGood: true);
        ExpenseComparison = CompareWithPreviousYear(report.Total.Expenses, report.PreviousYear?.Expenses, higherIsGood: false);
        HasData = report.Total.Income != 0 || report.Total.Expenses != 0;

        var invested = await reports.GetInvestedSavingsAsync(from, to, AccountIds);
        InvestedRateText = MoneyFormat.Percent(invested.RateOf(report.Total.Income));
        BalanceToolTip = SavingsToolTip.Rows(report.Total, invested);

        await LoadChartsAsync(from, to);
        TopPayees.ReplaceWith(ToRanking(report.TopPayees));
        TopPayers.ReplaceWith(ToRanking(report.TopPayers));
    }

    partial void OnSelectedGranularityChanged(Option<TimeGranularity>? value)
    {
        if (Period is { From: { } from, To: { } to })
        {
            _ = RunAsync(() => LoadChartsAsync(from, to));
        }
    }

    private async Task LoadChartsAsync(DateOnly from, DateOnly to) =>
        BuildCharts(await reports.GetCashflowByPeriodAsync(from, to, Granularity, AccountIds));

    private void BuildCharts(IReadOnlyList<PeriodCashflow> months)
    {
        var theme = ChartTheme.Current;
        CashflowMonthAxes = [Charts.PeriodAxis(months.Select(m => m.Start), Granularity, theme)];
        CashflowMoneyAxes = [Charts.MoneyAxis(theme)];
        CostMonthAxes = [Charts.PeriodAxis(months.Select(m => m.Start), Granularity, theme)];
        CostMoneyAxes = [Charts.MoneyAxis(theme, startAtZero: true)];
        CashflowSeries =
        [
            Charts.Columns("Einnahmen", months.Select(m => m.Summary.Income), ChartColors.Income),
            Charts.Columns("Ausgaben", months.Select(m => m.Summary.Expenses), ChartColors.Expense),
            Charts.Line("Überschuss", months.Select(m => m.Summary.Balance), ChartColors.Accent),
        ];
        CostSeries =
        [
            CostColumns("Fixkosten", months, m => m.FixedExpenses, ChartColors.Fixed, CostKind.Fixed),
            CostColumns("Variable Kosten", months, m => m.VariableExpenses, ChartColors.Variable, CostKind.Variable),
        ];
    }

    /// <summary>Säulen je Abschnitt; ein Klick auf eine Säule zeigt die Buchungen dieser Kostenart in diesem Abschnitt.</summary>
    private StackedColumnSeries<double> CostColumns(string name, IReadOnlyList<PeriodCashflow> months,
        Func<PeriodCashflow, decimal> amountOf, string color, CostKind kind)
    {
        var series = Charts.StackedColumns(name, months.Select(amountOf), color);
        series.ChartPointPointerDown += (_, point) => ShowMonthCosts(kind, months, point);
        return series;
    }

    [RelayCommand]
    private void ShowFixedCosts() => ShowCosts(CostKind.Fixed);

    [RelayCommand]
    private void ShowVariableCosts() => ShowCosts(CostKind.Variable);

    private void ShowCosts(CostKind kind)
    {
        if (Period is { From: { } from, To: { } to })
        {
            ShowCosts(kind, from, to);
        }
    }

    /// <summary>Abschnitte sind schon auf den Zeitraum gekürzt – die Säule zählt genau diese Tage.</summary>
    private void ShowMonthCosts(CostKind kind, IReadOnlyList<PeriodCashflow> months, ChartPoint? point)
    {
        var index = point is null ? -1 : (int)point.Coordinate.SecondaryValue;
        if (index >= 0 && index < months.Count)
        {
            ShowCosts(kind, months[index].Start, months[index].End);
        }
    }

    private void ShowCosts(CostKind kind, DateOnly from, DateOnly to) =>
        navigator.ShowSearchTransactions(kind == CostKind.Fixed ? "kosten:fix" : "kosten:var", from, to, SingleAccountId);

    private static PeriodComparison? CompareWithPreviousYear(decimal current, decimal? previous, bool higherIsGood) =>
        previous is { } value ? PeriodComparison.Of(current, value, higherIsGood, VersusPreviousYear) : null;

    private static IEnumerable<RankingRow> ToRanking(IReadOnlyList<CounterpartyTotal> totals)
    {
        var max = totals.Count == 0 ? 1 : totals.Max(t => t.Amount);
        return totals.Select(t => new RankingRow(t.Name, t.Amount, t.Count, max == 0 ? 0 : (double)(t.Amount / max)));
    }
}
