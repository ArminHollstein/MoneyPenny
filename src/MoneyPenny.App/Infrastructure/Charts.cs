using LiveChartsCore;
using LiveChartsCore.Kernel;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using MoneyPenny.Domain.Common;
using SkiaSharp;
using Wpf.Ui.Appearance;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Feste Bedeutungsfarben der Auswertungen – überall gleich, damit Diagramme auf einen Blick lesbar sind.</summary>
public static class ChartColors
{
    public const string Income = "#22C55E";
    public const string Expense = "#F43F5E";
    public const string Accent = "#6366F1";
    public const string Fixed = "#F59E0B";
    public const string Variable = "#38BDF8";
    public const string Neutral = "#94A3B8";

    /// <summary>Farbe eines Eintrags: eigene Farbe, sonst aus der Palette nach Position.</summary>
    public static string ForIndex(string? own, int index) =>
        string.IsNullOrWhiteSpace(own) ? ColorPalette.Colors[index % ColorPalette.Colors.Count] : own;
}

/// <summary>Theme-abhängige Farben für Achsen, Legende und Tooltip (LiveCharts zeichnet selbst und kennt das WPF-UI-Theme nicht).</summary>
public sealed class ChartTheme
{
    private readonly SKColor _text;
    private readonly SKColor _separator;
    private readonly SKColor _tooltipBackground;

    private ChartTheme(SKColor text, SKColor separator, SKColor tooltipBackground, string emphasis)
    {
        Emphasis = emphasis;
        _text = text;
        _separator = separator;
        _tooltipBackground = tooltipBackground;
    }

    // Bei jedem Zugriff eine neue Paint: LiveCharts entfernt beim Ersetzen einer Achse deren Paint vom Canvas – eine
    // geteilte Instanz verschwände damit auch bei der neuen Achse und allen anderen Diagrammen (keine Beschriftung mehr).
    public SolidColorPaint Text => new(_text);
    public SolidColorPaint Separator => new(_separator, 1);
    public SolidColorPaint TooltipBackground => new(_tooltipBackground);

    /// <summary>Linienfarbe mit maximalem Kontrast zum Hintergrund, z. B. für das Nettovermögen über gestapelten Flächen.</summary>
    public string Emphasis { get; }

    public static ChartTheme Current => ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark ? Dark : Light;

    private static readonly ChartTheme Dark = new(new SKColor(0xE4, 0xE4, 0xE7), new SKColor(0xFF, 0xFF, 0xFF, 0x1A), new SKColor(0x2B, 0x2B, 0x33), "#F4F4F5");
    private static readonly ChartTheme Light = new(new SKColor(0x3F, 0x3F, 0x46), new SKColor(0x00, 0x00, 0x00, 0x14), new SKColor(0xFF, 0xFF, 0xFF), "#18181B");
}

/// <summary>Factory für die Serien und Achsen der Auswertungen mit einheitlicher Gestaltung und deutscher Beschriftung.</summary>
public static class Charts
{
    private const float TextSize = 12;

    public static SKColor Color(string hex) => SKColor.Parse(hex);

    public static string Money(double value) => MoneyFormat.Format((decimal)value);

    /// <summary>Kurzform für Achsen: "12.345 €" ohne Cent.</summary>
    public static string MoneyShort(double value) => value.ToString("#,##0 €", MoneyFormat.Culture);

    public static ColumnSeries<double> Columns(string name, IEnumerable<decimal> values, string hex) => new()
    {
        Name = name,
        Values = ToDoubles(values),
        Fill = new SolidColorPaint(Color(hex)),
        Stroke = null,
        MaxBarWidth = 22,
        Padding = 3,
        YToolTipLabelFormatter = point => Money(point.Coordinate.PrimaryValue),
    };

    public static StackedColumnSeries<double> StackedColumns(string name, IEnumerable<decimal> values, string hex) => new()
    {
        Name = name,
        Values = ToDoubles(values),
        Fill = new SolidColorPaint(Color(hex)),
        Stroke = null,
        MaxBarWidth = 28,
        YToolTipLabelFormatter = point => Money(point.Coordinate.PrimaryValue),
    };

    public static LineSeries<double> Line(string name, IEnumerable<decimal> values, string hex, bool filled = false, bool dashed = false) => new()
    {
        Name = name,
        Values = ToDoubles(values),
        Stroke = new SolidColorPaint(Color(hex), 2.5f) { PathEffect = dashed ? new DashEffect([6, 4]) : null },
        Fill = filled ? new SolidColorPaint(Color(hex).WithAlpha(0x30)) : null,
        GeometrySize = 0,
        GeometryFill = null,
        GeometryStroke = null,
        LineSmoothness = 0.2,
        YToolTipLabelFormatter = point => Money(point.Coordinate.PrimaryValue),
    };

    public static StackedAreaSeries<double> StackedArea(string name, IEnumerable<decimal> values, string hex) => new()
    {
        Name = name,
        Values = ToDoubles(values),
        Fill = new SolidColorPaint(Color(hex).WithAlpha(0xB0)),
        Stroke = new SolidColorPaint(Color(hex), 1.5f),
        GeometrySize = 0,
        GeometryFill = null,
        GeometryStroke = null,
        LineSmoothness = 0.2,
        YToolTipLabelFormatter = point => Money(point.Coordinate.PrimaryValue),
    };

    /// <summary>Ein Segment eines Ringdiagramms.</summary>
    public static PieSeries<double> Slice(string name, decimal value, string hex) => new()
    {
        Name = name,
        Values = [(double)value],
        Fill = new SolidColorPaint(Color(hex)),
        Stroke = null,
        InnerRadius = 70,
        HoverPushout = 6,
        ToolTipLabelFormatter = point => $"{Money(point.Coordinate.PrimaryValue)} ({point.StackedValue!.Share:P1})",
    };

    /// <summary>X-Achse mit Monatsnamen ("Jan 26").</summary>
    public static Axis MonthAxis(IEnumerable<DateOnly> months, ChartTheme theme) =>
        LabelAxis(months.Select(m => m.ToString("MMM yy", MoneyFormat.Culture).Replace(".", "")), theme);

    /// <summary>X-Achse für Abschnitte einer Zeitachse, beschriftet nach <see cref="PeriodLabel"/>.</summary>
    public static Axis PeriodAxis(IEnumerable<DateOnly> starts, TimeGranularity granularity, ChartTheme theme) =>
        LabelAxis(starts.Select(s => PeriodLabel(s, granularity)), theme);

    /// <summary>"05.12.", "KW 49/26", "Dez 26", "Q4 26", "H2 26" oder "2026" – je nach Einteilung.</summary>
    public static string PeriodLabel(DateOnly start, TimeGranularity granularity) => granularity switch
    {
        TimeGranularity.Day => start.ToString("dd.MM.", MoneyFormat.Culture),
        TimeGranularity.Week => $"KW {System.Globalization.ISOWeek.GetWeekOfYear(start.ToDateTime(TimeOnly.MinValue))}/" +
                                $"{System.Globalization.ISOWeek.GetYear(start.ToDateTime(TimeOnly.MinValue)) % 100:00}",
        TimeGranularity.Month => start.ToString("MMM yy", MoneyFormat.Culture).Replace(".", ""),
        TimeGranularity.Quarter => $"Q{(start.Month - 1) / 3 + 1} {start:yy}",
        TimeGranularity.HalfYear => $"H{(start.Month <= 6 ? 1 : 2)} {start:yy}",
        _ => start.Year.ToString(MoneyFormat.Culture),
    };

    /// <summary>X-Achse für Stichtage: täglich mit Tag und Monat ("17.11."), sonst wie <see cref="MonthAxis"/>.</summary>
    public static Axis DateAxis(IEnumerable<DateOnly> dates, bool daily, ChartTheme theme) =>
        daily ? LabelAxis(dates.Select(d => d.ToString("dd.MM.", MoneyFormat.Culture)), theme) : MonthAxis(dates, theme);

    public static Axis LabelAxis(IEnumerable<string> labels, ChartTheme theme) => new()
    {
        Labels = labels.ToArray(),
        LabelsPaint = theme.Text,
        TextSize = TextSize,
        SeparatorsPaint = null,
    };

    /// <summary>Betragsachse; Achsen gehören in LiveCharts zu genau einem Diagramm, daher je Diagramm neu erzeugen.</summary>
    public static Axis MoneyAxis(ChartTheme theme, bool startAtZero = false) => new()
    {
        Labeler = MoneyShort,
        MinLimit = startAtZero ? 0 : null,
        LabelsPaint = theme.Text,
        TextSize = TextSize,
        SeparatorsPaint = theme.Separator,
    };

    private static double[] ToDoubles(IEnumerable<decimal> values) => values.Select(v => (double)v).ToArray();
}

/// <summary>Hebt im Ringdiagramm das Segment eines Listeneintrags hervor: herausgerückt, die übrigen abgeblendet.</summary>
public sealed class SliceHighlighter<TRow> where TRow : class
{
    private const double ActivePushout = 10;
    private const byte DimmedAlpha = 0x50;

    private readonly Dictionary<TRow, (PieSeries<double> Slice, SKColor Color)> _slices = [];

    /// <summary>Merkt sich je Eintrag sein Segment und liefert die Segmente fürs Diagramm.</summary>
    public ISeries[] Build(IEnumerable<TRow> rows, Func<TRow, PieSeries<double>> slice)
    {
        _slices.Clear();
        foreach (var row in rows)
        {
            var series = slice(row);
            _slices[row] = (series, ((SolidColorPaint)series.Fill!).Color);
        }
        return _slices.Values.Select(s => (ISeries)s.Slice).ToArray();
    }

    private TRow? _hovered;
    private TRow? _selected;

    /// <summary>Eintrag unter der Maus; <c>null</c> zeigt wieder den ausgewählten bzw. alle Segmente normal.</summary>
    public void Highlight(TRow? row)
    {
        _hovered = row;
        Apply();
    }

    /// <summary>Dauerhaft hervorgehobener Eintrag, solange die Maus nicht über einem anderen steht.</summary>
    public void Select(TRow? row)
    {
        _selected = row;
        Apply();
    }

    /// <summary>Ein Eintrag ohne Segment zählt wie keiner.</summary>
    private void Apply()
    {
        var active = _hovered is not null && _slices.ContainsKey(_hovered) ? _hovered
            : _selected is not null && _slices.ContainsKey(_selected) ? _selected
            : null;
        foreach (var (key, (slice, color)) in _slices)
        {
            var isActive = key.Equals(active);
            slice.Pushout = isActive ? ActivePushout : 0;
            // Neue Paint statt Farbwechsel an der alten: nur das Ersetzen der Fill-Property löst ein Neuzeichnen aus.
            slice.Fill = new SolidColorPaint(active is null || isActive ? color : color.WithAlpha(DimmedAlpha));
        }
    }
}
