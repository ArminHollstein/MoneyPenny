using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

public enum AllocationView
{
    AccountType,
    AssetClass,
    Single,
}

public sealed record AllocationRow(string Name, decimal Value, string Color, double Percent)
{
    public string PercentText => Percent.ToString("P1", MoneyFormat.Culture);
}

/// <summary>Entwicklung des Nettovermögens im Zeitraum und Aufteilung des Vermögens an seinem Ende.</summary>
public sealed partial class WealthReportViewModel(WealthReportService reports, CashflowReportService cashflow, DialogService dialogs)
    : PageViewModel(dialogs)
{
    private const string DepotGroup = "Depots";
    private const string DepotColor = "#EC4899";

    private readonly SliceHighlighter<AllocationRow> _highlighter = new();
    private WealthReport? _report;
    private AverageSavings? _average;
    private bool _savingsEdited;
    private bool _applyingAverage;

    private sealed record Slice(string Name, decimal Value, string? Color);

    /// <summary>Ausgewerteter Zeitraum, höchstens bis heute.</summary>
    public DateRange? Period { get; set; }

    /// <summary>Einbezogene Konten samt der über sie abgerechneten Depots; <c>null</c> = alle.</summary>
    public IReadOnlySet<int>? AccountIds { get; set; }

    public IReadOnlyList<Option<AllocationView>> AllocationViews { get; } =
    [
        new(AllocationView.AccountType, "Nach Kontoart"),
        new(AllocationView.AssetClass, "Nach Anlageklasse"),
        new(AllocationView.Single, "Einzelne Konten & Depots"),
    ];

    public ObservableCollection<AllocationRow> Allocation { get; } = [];

    [ObservableProperty]
    public partial Option<AllocationView>? SelectedAllocationView { get; set; }

    /// <summary>Nettovermögen am Ende des Zeitraums.</summary>
    [ObservableProperty]
    public partial decimal NetWorth { get; set; }

    [ObservableProperty]
    public partial decimal StartNetWorth { get; set; }

    [ObservableProperty]
    public partial decimal Change { get; set; }

    [ObservableProperty]
    public partial string EndText { get; set; } = "";

    [ObservableProperty]
    public partial string StartText { get; set; } = "";

    /// <summary>Veränderung in Prozent des Anfangsstands; leer, wenn der Anfang 0 oder negativ ist.</summary>
    [ObservableProperty]
    public partial string? ChangePercentText { get; set; }

    [ObservableProperty]
    public partial string EmptyText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    public partial ISeries[] HistorySeries { get; set; } = [];

    [ObservableProperty]
    public partial ISeries[] AllocationSeries { get; set; } = [];

    /// <summary>Zeile der Aufteilung unter der Maus; ihr Segment wird im Diagramm hervorgehoben.</summary>
    [ObservableProperty]
    public partial AllocationRow? HoveredAllocation { get; set; }

    [ObservableProperty]
    public partial Axis[] MonthAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] MoneyAxes { get; set; } = [];

    /// <summary>Sparziel in Euro (Texteingabe); leer = keine Prognose.</summary>
    [ObservableProperty]
    public partial string GoalAmountText { get; set; } = "";

    /// <summary>Monatliche Sparrate; vorbelegt mit dem Durchschnitt der letzten Monate, überschreibbar.</summary>
    [ObservableProperty]
    public partial string MonthlySavingsText { get; set; } = "";

    /// <summary>Angenommene Rendite in Prozent pro Jahr; 0 = keine.</summary>
    [ObservableProperty]
    public partial string AnnualReturnText { get; set; } = "0";

    [ObservableProperty]
    public partial string GoalResultText { get; set; } = "";

    [ObservableProperty]
    public partial string GoalAssumptionsText { get; set; } = "";

    partial void OnGoalAmountTextChanged(string value) => UpdateGoal();

    partial void OnMonthlySavingsTextChanged(string value)
    {
        if (!_applyingAverage)
        {
            _savingsEdited = true;
        }
        UpdateGoal();
    }

    partial void OnAnnualReturnTextChanged(string value) => UpdateGoal();

    partial void OnSelectedAllocationViewChanged(Option<AllocationView>? value) => BuildAllocation();

    partial void OnHoveredAllocationChanged(AllocationRow? value) => _highlighter.Highlight(value);

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }
        _report = await reports.GetWealthAsync(from, to, AccountIds);
        HasData = _report.Series.Count > 0;
        if (!HasData)
        {
            EmptyText = from > DateConversions.Today
                ? "Der gewählte Zeitraum liegt in der Zukunft."
                : "Im gewählten Zeitraum gibt es noch keine Konten oder Depots mit Stand – lege welche an oder wähle einen anderen Zeitraum.";
            return;
        }

        NetWorth = _report.EndNetWorth;
        StartNetWorth = _report.StartNetWorth;
        Change = _report.Change;
        EndText = $"Nettovermögen am {to:dd.MM.yyyy}";
        StartText = $"Stand am {from.AddDays(-1):dd.MM.yyyy}";
        ChangePercentText = StartNetWorth > 0 ? $"{(Change > 0 ? "+" : "")}{MoneyFormat.Percent(Change / StartNetWorth)} ggü. Anfang" : null;

        BuildHistory(_report);
        SelectedAllocationView ??= AllocationViews[0];
        BuildAllocation();
        await LoadSavingsRateAsync();
    }

    /// <summary>Übernimmt den Durchschnittsüberschuss als Sparrate, solange der Nutzer keine eigene eingetragen hat.</summary>
    private async Task LoadSavingsRateAsync()
    {
        _average = await cashflow.GetAverageSavingsAsync(DateConversions.Today, accountIds: AccountIds);
        if (!_savingsEdited)
        {
            _applyingAverage = true;
            MonthlySavingsText = AmountParser.Format(_average?.Monthly ?? 0);
            _applyingAverage = false;
        }
        UpdateGoal();
    }

    private void UpdateGoal()
    {
        if (_applyingAverage)
        {
            return;
        }

        var inputs = ReadGoalInputs();
        GoalAssumptionsText = inputs is null ? "" : DescribeAssumptions(inputs);
        GoalResultText = DescribeGoal(inputs);
    }

    private sealed record GoalInputs(decimal Target, decimal MonthlySavings, decimal AnnualReturn);

    private GoalInputs? ReadGoalInputs()
    {
        if (!AmountParser.TryParse(GoalAmountText, out var target) || target <= 0
            || !AmountParser.TryParse(MonthlySavingsText, out var savings)
            || !AmountParser.TryParse(AnnualReturnText.Replace("%", ""), out var returnPercent) || returnPercent is < -50 or > 50)
        {
            return null;
        }
        return new GoalInputs(target, savings, returnPercent / 100);
    }

    private string DescribeGoal(GoalInputs? inputs)
    {
        if (string.IsNullOrWhiteSpace(GoalAmountText))
        {
            return "Gib ein Sparziel ein, um zu sehen, wann du es erreichst.";
        }
        if (inputs is null)
        {
            return "Bitte Sparziel, Sparrate und Rendite als Zahlen eingeben (Ziel größer 0).";
        }
        var months = SavingsGoalProjection.MonthsToReach(NetWorth, inputs.Target, inputs.MonthlySavings, inputs.AnnualReturn);
        return months switch
        {
            0 => $"Dein Nettovermögen von {MoneyFormat.Format(NetWorth)} liegt schon über dem Ziel von {MoneyFormat.Format(inputs.Target)}.",
            null => $"Mit dieser Sparrate wird das Ziel von {MoneyFormat.Format(inputs.Target)} nicht erreicht (länger als 100 Jahre).",
            { } m => $"Du erreichst {MoneyFormat.Format(inputs.Target)} voraussichtlich im {MonthName(DateConversions.Today.AddMonths(m))} – in {DescribeDuration(m)}.",
        };
    }

    private string DescribeAssumptions(GoalInputs inputs)
    {
        var rate = $"{MoneyFormat.Format(inputs.MonthlySavings)} pro Monat" +
                   (_average is { } a && !_savingsEdited ? $" (Ø Überschuss der letzten {a.Months} Monate)" : "");
        var yield = inputs.AnnualReturn == 0 ? "ohne Rendite" : $"{(inputs.AnnualReturn * 100).ToString("0.##", MoneyFormat.Culture)} % Rendite pro Jahr";
        return $"Annahmen: Start mit dem Nettovermögen von {MoneyFormat.Format(NetWorth)}, Sparrate {rate}, {yield}, " +
               "gleichbleibend und ohne Steuern und Inflation. Eine Prognose, keine Zusage.";
    }

    private static string DescribeDuration(int months)
    {
        var (years, rest) = (months / 12, months % 12);
        return (years, rest) switch
        {
            (0, _) => $"{rest} Monat(en)",
            (_, 0) => $"{years} Jahr(en)",
            _ => $"{years} Jahr(en) und {rest} Monat(en)",
        };
    }

    private static string MonthName(DateOnly date) => date.ToString("MMMM yyyy", MoneyFormat.Culture);

    /// <summary>Vermögenswerte gestapelt nach Kontoart bzw. Depots, Nettovermögen als Linie darüber.</summary>
    private void BuildHistory(WealthReport report)
    {
        var theme = ChartTheme.Current;
        var groups = report.Series.Where(s => s.AccountType?.IsLiability() != true)
            .GroupBy(GroupOf)
            .Select(g => Charts.StackedArea(g.Key.Name, SumByDate(g, report.Dates.Count), g.Key.Color));
        var liabilities = report.Series.Where(s => s.AccountType?.IsLiability() == true).ToList();

        var series = new List<ISeries>(groups);
        if (liabilities.Count > 0)
        {
            series.Add(Charts.Line("Verbindlichkeiten", SumByDate(liabilities, report.Dates.Count), ChartColors.Expense, dashed: true));
        }
        series.Add(Charts.Line("Nettovermögen", report.NetWorth, theme.Emphasis));

        HistorySeries = series.ToArray();
        MonthAxes = [Charts.DateAxis(report.Dates, report.IsDaily, theme)];
        MoneyAxes = [Charts.MoneyAxis(theme)];
    }

    private void BuildAllocation()
    {
        if (_report is null || !HasData)
        {
            return;
        }

        var assets = _report.Series.Where(s => s.AccountType?.IsLiability() != true && s.End > 0).ToList();
        var slices = (SelectedAllocationView?.Value ?? AllocationView.AccountType) switch
        {
            AllocationView.Single => assets.Select(s => new Slice(s.Name, s.End, s.Color ?? GroupOf(s).Color)),
            AllocationView.AssetClass => ByAssetClass(assets, _report),
            _ => assets.GroupBy(GroupOf).Select(g => new Slice(g.Key.Name, g.Sum(s => s.End), g.Key.Color)),
        };

        var ordered = slices.Where(s => s.Value > 0).OrderByDescending(s => s.Value).ToList();
        var total = ordered.Sum(s => s.Value);
        var rows = ordered.Select((s, i) => new AllocationRow(s.Name, s.Value, ChartColors.ForIndex(s.Color, i), (double)(s.Value / total))).ToList();

        Allocation.ReplaceWith(rows);
        AllocationSeries = _highlighter.Build(rows, r => Charts.Slice(r.Name, r.Value, r.Color));
    }

    /// <summary>Konten als Liquidität, Sparanlagen bzw. Altersvorsorge, Wertpapiere nach ihrer Anlageklasse.</summary>
    private const string PensionGroup = "Altersvorsorge";

    private static IEnumerable<Slice> ByAssetClass(IReadOnlyList<WealthSeries> assets, WealthReport report)
    {
        var accounts = assets.Where(s => !s.IsDepot)
            .GroupBy(s => s.AccountType is { } type && type.IsPension() ? PensionGroup
                : s.AccountType is AccountType.FixedDeposit or AccountType.SavingsBook or AccountType.BuildingSavings
                    or AccountType.CapitalFormingSavings
                ? "Festgeld & Sparverträge"
                : "Liquidität")
            .Select(g => new Slice(g.Key, g.Sum(s => s.End), null));
        var securities = report.SecuritiesByAssetClass.Select(v => new Slice(DisplayNames.Of(v.AssetClass), v.Value, null));
        return accounts.Concat(securities);
    }

    private static (string Name, string Color) GroupOf(WealthSeries series) => series.AccountType is { } type
        ? (DisplayNames.PluralOf(type), ColorPalette.Colors[(int)type % ColorPalette.Colors.Count])
        : (DepotGroup, DepotColor);

    private static IEnumerable<decimal> SumByDate(IEnumerable<WealthSeries> series, int dates)
    {
        var list = series.ToList();
        return Enumerable.Range(0, dates).Select(i => list.Sum(s => s.Values[i]));
    }
}
