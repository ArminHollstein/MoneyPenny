using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels;

/// <summary>
/// Kursverlauf der ausgewählten Position: Tageskurse im gewählten Zeitraum, der Ø Einstand als Vergleichslinie und die
/// eigenen Käufe und Verkäufe als Punkte – dazu Veränderung, Hoch und Tief im Zeitraum.
/// </summary>
public sealed partial class PriceChartViewModel : ObservableObject
{
    private PositionView? _position;
    private PriceChartData? _data;

    /// <summary>Zeitraum des Kurses; „Seit Kauf“ beginnt beim ersten Kauf bzw. der ersten Einlieferung der Position.</summary>
    public DateRangeFilterViewModel Period { get; }

    public PriceChartViewModel()
    {
        var shortcuts = PeriodShortcuts.ForPriceChart();
        Period = new DateRangeFilterViewModel(shortcuts[2], shortcuts);
        Period.Changed += Refresh;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPosition))]
    public partial string? Title { get; set; }

    [ObservableProperty]
    public partial bool HasPrices { get; set; }

    /// <summary>Was statt des Diagramms zu tun ist: Position wählen oder Kurse nachladen.</summary>
    [ObservableProperty]
    public partial string? Hint { get; set; }

    [ObservableProperty]
    public partial string CurrentText { get; set; } = "";

    [ObservableProperty]
    public partial string CurrentDateText { get; set; } = "";

    [ObservableProperty]
    public partial decimal? Change { get; set; }

    [ObservableProperty]
    public partial string ChangeText { get; set; } = "";

    [ObservableProperty]
    public partial string HighLowText { get; set; } = "";

    [ObservableProperty]
    public partial decimal? DistanceToCost { get; set; }

    [ObservableProperty]
    public partial string DistanceToCostText { get; set; } = "";

    [ObservableProperty]
    public partial ISeries[] Series { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] XAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] YAxes { get; set; } = [];

    public bool HasPosition => Title is not null;

    /// <summary>Farben für Tooltip und Legende; beim Neuaufbau aus dem aktuellen Theme.</summary>
    [ObservableProperty]
    public partial ChartTheme Theme { get; set; } = ChartTheme.Current;

    public void Show(PositionView? position, PriceChartData? data)
    {
        _position = position;
        _data = data;
        Title = position?.Security.Name;
        Period.Refresh(data?.Trades.FirstOrDefault()?.Date);
        Refresh();
    }

    private void Refresh()
    {
        var points = Visible();
        var statistics = PriceSeries.Statistics(points);
        HasPrices = statistics is not null && points.Count >= 2;
        Hint = _position is null ? "Position in der Tabelle anklicken, um ihren Kursverlauf zu sehen."
            : !HasPrices && _data is { Prices.Count: > 0 } ? "Im gewählten Zeitraum liegen weniger als zwei Kurse vor."
            : !HasPrices ? "Für diese Position gibt es noch keinen Kursverlauf. Unter „Wertpapiere & Kurse“ → „Kurshistorie laden“ nachladen."
            : null;
        if (_position is null || statistics is null)
        {
            Series = [];
            return;
        }

        var averageCost = _position.State.AverageCost;
        CurrentText = MoneyFormat.Format(statistics.Current.Price);
        CurrentDateText = $"Stand {statistics.Current.Date:dd.MM.yyyy}";
        Change = statistics.Change;
        ChangeText = $"{MoneyFormat.Percent(statistics.ChangePercent)}  ·  {MoneyFormat.Format(statistics.Change, signed: true)} je Stück seit {statistics.Start.Date:dd.MM.yyyy}";
        HighLowText = $"Hoch {MoneyFormat.Format(statistics.High.Price)} ({statistics.High.Date:dd.MM.yy})  ·  "
                      + $"Tief {MoneyFormat.Format(statistics.Low.Price)} ({statistics.Low.Date:dd.MM.yy})";
        DistanceToCost = averageCost == 0 ? null : (statistics.Current.Price - averageCost) / averageCost;
        DistanceToCostText = $"Ø Einstand {MoneyFormat.Format(averageCost)}";
        BuildChart(points, averageCost);
    }

    /// <summary>Kurse im gewählten Zeitraum; der Kurs am Starttag bzw. davor dient als Anfangswert für die Veränderung.</summary>
    private IReadOnlyList<PricePoint> Visible()
    {
        if (_data is not { Prices.Count: > 0 } data || Period.Range is not { From: { } from, To: { } to })
        {
            return [];
        }
        return PriceSeries.Since(data.Prices, from).Where(p => p.Date <= to).ToList();
    }

    private void BuildChart(IReadOnlyList<PricePoint> points, decimal averageCost)
    {
        var theme = Theme = ChartTheme.Current;
        var first = points[0].Date;
        var trades = _data!.Trades.Where(t => t.Date >= first).ToList();

        XAxes =
        [
            new Axis
            {
                Labeler = DayLabel,
                LabelsPaint = theme.Text,
                TextSize = 12,
                SeparatorsPaint = null,
                MinStep = 7,
                MinLimit = first.DayNumber,
                MaxLimit = points[^1].Date.DayNumber,
            },
        ];
        YAxes = [new Axis { Labeler = Charts.Money, LabelsPaint = theme.Text, TextSize = 12, SeparatorsPaint = theme.Separator }];
        Series =
        [
            new LineSeries<ObservablePoint>
            {
                Name = "Kurs",
                Values = points.Select(p => Point(p.Date, p.Price)).ToArray(),
                Stroke = new SolidColorPaint(Charts.Color(ChartColors.Accent), 2f),
                Fill = new SolidColorPaint(Charts.Color(ChartColors.Accent).WithAlpha(0x20)),
                GeometrySize = 0,
                GeometryFill = null,
                GeometryStroke = null,
                LineSmoothness = 0,
                YToolTipLabelFormatter = p => $"{DateText(p.Model!)}: {Charts.Money(p.Model!.Y ?? 0)}",
            },
            new LineSeries<ObservablePoint>
            {
                Name = "Ø Einstand",
                Values = [Point(first, averageCost), Point(points[^1].Date, averageCost)],
                Stroke = new SolidColorPaint(Charts.Color(ChartColors.Neutral), 1.5f) { PathEffect = new DashEffect([6, 4]) },
                Fill = null,
                GeometrySize = 0,
                GeometryFill = null,
                GeometryStroke = null,
                YToolTipLabelFormatter = p => $"Ø Einstand {Charts.Money(p.Model!.Y ?? 0)}",
            },
            TradeSeries("Kauf", trades.Where(t => t.IsBuy), ChartColors.Income),
            TradeSeries("Verkauf", trades.Where(t => !t.IsBuy), ChartColors.Expense),
        ];
    }

    private static ScatterSeries<ObservablePoint> TradeSeries(string name, IEnumerable<PriceChartTrade> trades, string hex)
    {
        var list = trades.ToList();
        return new ScatterSeries<ObservablePoint>
        {
            Name = name,
            Values = list.Select(t => Point(t.Date, t.Price)).ToArray(),
            Fill = new SolidColorPaint(Charts.Color(hex)),
            Stroke = null,
            GeometrySize = 10,
            YToolTipLabelFormatter = p =>
            {
                var trade = list[p.Index];
                return $"{name} {trade.Date:dd.MM.yyyy}: {trade.Quantity:#,##0.######} Stück zu {MoneyFormat.Format(trade.Price)}";
            },
        };
    }

    /// <summary>LiveCharts ruft den Labeler beim Ausmessen auch mit Werten außerhalb der Daten auf (z. B. negativ).</summary>
    private static string DayLabel(double value) =>
        value >= 0 && value <= DateOnly.MaxValue.DayNumber ? DateOnly.FromDayNumber((int)value).ToString("dd.MM.yy") : "";

    private static ObservablePoint Point(DateOnly date, decimal price) => new(date.DayNumber, (double)price);

    private static string DateText(ObservablePoint point) => DateOnly.FromDayNumber((int)(point.X ?? 0)).ToString("dd.MM.yyyy");
}
