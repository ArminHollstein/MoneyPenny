using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Kernel;
using LiveChartsCore.SkiaSharpView;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>Eintrag der Legende unter den gestapelten Säulen; ein Klick blendet die Kategorie aus und wieder ein.</summary>
public sealed partial class CategoryTrendLegendItem(CategoryTrendSegment segment, string color, ISeries series,
    Action<CategoryTrendLegendItem> toggled) : ObservableObject
{
    public ISeries Series { get; } = series;
    public CategoryTrendSegment Segment { get; } = segment;
    public string Color { get; } = color;
    public string Name => Segment.Name;

    /// <summary>Bei „Weitere“ die zusammengefassten Kategorien, sonst die Summe über den Zeitraum.</summary>
    public string ToolTip => Segment.IsOther
        ? $"{MoneyFormat.Format(Segment.Total)}: {string.Join(", ", Segment.OtherNames ?? [])}"
        : MoneyFormat.Format(Segment.Total);

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = series.IsVisible;

    partial void OnIsVisibleChanged(bool value)
    {
        Series.IsVisible = value;
        toggled(this);
    }
}

/// <summary>
/// Ausgaben oder Einnahmen je Kategorie und Zeitabschnitt als gestapelte Säulen. Die gewählte Kategorie bestimmt die Segmente:
/// keine = Hauptkategorien, mit Unterkategorien = deren Kinder, ohne Unterkategorien = nur sie selbst.
/// Richtung und Ebene gleicht <see cref="CategoryReportViewModel"/> mit dem Ringdiagramm ab.
/// </summary>
public sealed partial class CategoryTrendViewModel(CashflowReportService reports, CategoryService categories, DialogService dialogs)
    : PageViewModel(dialogs)
{
    /// <summary>Höchstens so viele Namen im Tooltip von „Weitere“, der Rest als Anzahl.</summary>
    private const int OtherNamesInToolTip = 4;

    private const string AverageName = "Durchschnitt";

    private CategoryTrend? _trend;
    private LineSeries<double>? _averageLine;

    private CategoryDirection _direction = CategoryDirection.Expense;
    private int? _categoryId;
    private CategoryHierarchy? _hierarchy;

    /// <summary>Unterdrückt Rückmeldung und Neuladen, solange die Auswahl vom Programm gesetzt wird.</summary>
    private bool _syncing;

    /// <summary>Ausgeblendete Segmente bleiben beim Wechsel von Zeitraum oder Einteilung ausgeblendet, nicht beim Wechsel der Ebene.</summary>
    private readonly HashSet<(int? CategoryId, bool IsDirect, bool IsOther)> _hidden = [];

    /// <summary>Der Nutzer hat im Filter eine Kategorie gewählt; Argument ist die Ebene, die das Ringdiagramm zeigen soll.</summary>
    public event Action<int?>? LevelSelected;

    /// <summary>Zeitraum ohne Zukunftsmonate, wie im Reiter Einnahmen &amp; Ausgaben.</summary>
    public DateRange? Period { get; set; }

    /// <summary>Bei „Alles“: Säulen erst ab dem ersten Abschnitt mit Betrag, statt ab der ersten Buchung überhaupt.</summary>
    public bool StartsAtFirstAmount { get; set; }

    public ReportAccountScope? Scope { get; set; }

    public IReadOnlyList<Option<TimeGranularity>> Granularities { get; } = DisplayNames.OptionsOf<TimeGranularity>(DisplayNames.Of);

    [ObservableProperty]
    public partial Option<TimeGranularity>? SelectedGranularity { get; set; } = new(TimeGranularity.Month, DisplayNames.Of(TimeGranularity.Month));

    private TimeGranularity Granularity => SelectedGranularity?.Value ?? TimeGranularity.Month;

    /// <summary>„Alle Kategorien“ und alle Kategorien der Richtung, eingerückt nach Ebene.</summary>
    public ObservableCollection<CategoryOption> Categories { get; } = [];

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    public ObservableCollection<CategoryTrendLegendItem> Legend { get; } = [];

    [ObservableProperty]
    public partial ISeries[] Series { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] PeriodAxes { get; set; } = [];

    [ObservableProperty]
    public partial Axis[] MoneyAxes { get; set; } = [];

    [ObservableProperty]
    public partial bool HasData { get; set; }

    /// <summary>Durchschnitt der sichtbaren Kategorien je abgeschlossenem Abschnitt; <c>null</c> ohne Linie.</summary>
    [ObservableProperty]
    public partial string? AverageText { get; set; }

    /// <summary>Nur eine Kategorie ohne Aufteilung: keine Legende, Hilfetext ohne Segmente.</summary>
    [ObservableProperty]
    public partial bool IsSingleCategory { get; set; }

    /// <summary>Gewählte Kategorie im Filter; <c>null</c> = alle Hauptkategorien.</summary>
    public int? SelectedCategoryId => _categoryId;

    /// <summary>Gesicherte Auswahl für den Verlauf (Brotkrumen).</summary>
    public (int? CategoryId, TimeGranularity Granularity) Capture() => (_categoryId, Granularity);

    /// <summary>Stellt Richtung, Kategorie und Einteilung ohne Neuladen wieder her; geladen wird mit der Seite.</summary>
    public void Restore(bool showIncome, int? categoryId, TimeGranularity granularity)
    {
        _syncing = true;
        try
        {
            _direction = showIncome ? CategoryDirection.Income : CategoryDirection.Expense;
            _categoryId = categoryId;
            _hidden.Clear();
            SelectedGranularity = Granularities.FirstOrDefault(g => g.Value == granularity) ?? SelectedGranularity;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Das Ringdiagramm hat Richtung oder Ebene gewechselt (Drill-down, Brotkrumen, Umschaltung): der Filter folgt.</summary>
    public Task FollowLevelAsync(bool showIncome, int? parentId)
    {
        _direction = showIncome ? CategoryDirection.Income : CategoryDirection.Expense;
        if (_categoryId != parentId)
        {
            _hidden.Clear();
        }
        _categoryId = parentId;
        return RunAsync(LoadAsync);
    }

    partial void OnSelectedCategoryChanged(CategoryOption? value)
    {
        if (_syncing)
        {
            return;
        }
        _categoryId = value?.Id;
        _hidden.Clear();
        LevelSelected?.Invoke(_hierarchy is null ? _categoryId : LevelOf(_hierarchy, _categoryId));
        _ = RunAsync(LoadAsync);
    }

    partial void OnSelectedGranularityChanged(Option<TimeGranularity>? value)
    {
        if (!_syncing)
        {
            _ = RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private void ToggleSegment(CategoryTrendLegendItem item) => item.IsVisible = !item.IsVisible;

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }

        _hierarchy = await categories.GetHierarchyAsync();
        if (_categoryId is { } id && _hierarchy.Find(id) is null)
        {
            _categoryId = null;
        }
        SyncCategories(_hierarchy);

        var trend = await reports.GetCategoryTrendAsync(from, to, Granularity, _direction, _categoryId, Scope?.AccountIds);
        if (StartsAtFirstAmount)
        {
            trend = trend.WithoutLeadingEmptyPeriods();
        }
        HasData = !trend.IsEmpty;
        IsSingleCategory = IsSingle(_hierarchy, _categoryId);
        BuildChart(trend);
    }

    private void SyncCategories(CategoryHierarchy hierarchy)
    {
        _syncing = true;
        try
        {
            Categories.ReplaceWith(OptionsFor(hierarchy, _direction));
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == _categoryId) ?? LookupService.AllCategories;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void BuildChart(CategoryTrend trend)
    {
        var theme = ChartTheme.Current;
        var totals = Enumerable.Range(0, trend.Periods.Count).Select(trend.TotalOf).ToList();
        var labels = trend.Periods.Select(p => Charts.PeriodLabel(p.From!.Value, Granularity)).ToList();

        var legend = trend.Segments.Select((segment, index) =>
        {
            var color = ColorOf(segment, index);
            var series = SegmentColumns(segment, color, labels, totals, IsSingleCategory);
            series.IsVisible = !_hidden.Contains(Key(segment));
            return new CategoryTrendLegendItem(segment, color, series, Remember);
        }).ToList();

        _trend = trend;
        _averageLine = AverageLine(labels, totals);
        PeriodAxes = [Charts.LabelAxis(labels, theme)];
        MoneyAxes = [Charts.MoneyAxis(theme)];
        Series = [.. legend.Select(l => l.Series), _averageLine];
        Legend.ReplaceWith(legend);
        UpdateAverage();
    }

    private void Remember(CategoryTrendLegendItem item)
    {
        if (item.IsVisible)
        {
            _hidden.Remove(Key(item.Segment));
        }
        else
        {
            _hidden.Add(Key(item.Segment));
        }
        UpdateAverage();
    }

    /// <summary>Gestrichelte Linie auf Höhe des Durchschnitts; die Werte setzt <see cref="UpdateAverage"/>.</summary>
    private static LineSeries<double> AverageLine(IReadOnlyList<string> labels, IReadOnlyList<decimal> totals)
    {
        var line = Charts.Line(AverageName, [], ChartColors.Neutral, dashed: true);
        line.LineSmoothness = 0;
        line.XToolTipLabelFormatter = point => PeriodHeader(labels, totals, IndexOf(point));
        return line;
    }

    /// <summary>Durchschnitt über die sichtbaren Kategorien, damit die Linie zur Höhe der sichtbaren Säulen passt.</summary>
    private void UpdateAverage()
    {
        if (_trend is null || _averageLine is null)
        {
            return;
        }
        var visible = Legend.Where(l => l.IsVisible).Select(l => l.Segment).ToList();
        var average = visible.Count > 0 ? _trend.AverageOf(visible, DateConversions.Today) : null;
        _averageLine.IsVisible = average is not null;
        _averageLine.Values = average is { } value ? Enumerable.Repeat((double)value, _trend.Periods.Count).ToArray() : [];
        AverageText = average is { } shown ? AverageLabel(shown, Granularity) : null;
    }

    internal static string AverageLabel(decimal average, TimeGranularity granularity) =>
        $"Ø je {DisplayNames.Of(granularity)}: {MoneyFormat.Format(average)}";

    /// <summary>Säulensegmente einer Kategorie; ein Klick wählt sie im Filter (bzw. hebt die Auswahl auf).</summary>
    private StackedColumnSeries<double> SegmentColumns(CategoryTrendSegment segment, string color, IReadOnlyList<string> labels,
        IReadOnlyList<decimal> totals, bool isSingle)
    {
        var series = Charts.StackedColumns(segment.Name, segment.Amounts, color);
        series.XToolTipLabelFormatter = point => PeriodHeader(labels, totals, IndexOf(point));
        series.YToolTipLabelFormatter = point => AmountLabel(segment, (decimal)point.Coordinate.PrimaryValue, OtherNamesInToolTip);
        if (CanSelect(segment, isSingle))
        {
            series.ChartPointPointerDown += (_, _) => ToggleCategory(segment.CategoryId!.Value);
        }
        return series;
    }

    /// <summary>
    /// Wählt die Kategorie im Filter, wie eine Wahl von Hand (Ring und Liste folgen); ist sie schon gewählt, geht der Filter
    /// zurück auf ihre Elternkategorie.
    /// </summary>
    public void ToggleCategory(int categoryId)
    {
        var target = categoryId == _categoryId ? _hierarchy?.Find(categoryId)?.ParentId : categoryId;
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == target) ?? LookupService.AllCategories;
    }

    /// <summary>
    /// „Weitere“ und „Ohne Kategorie“ sind keine Kategorien, Beträge direkt in der Elternkategorie keine eigenen. Bei einer
    /// einzelnen Kategorie ist ihr (direktes) Segment sie selbst – ein Klick hebt die Auswahl auf.
    /// </summary>
    internal static bool CanSelect(CategoryTrendSegment segment, bool isSingle) =>
        segment is { IsOther: false, CategoryId: not null } && (!segment.IsDirect || isSingle);

    private static int IndexOf(ChartPoint? point) => point is null ? -1 : (int)point.Coordinate.SecondaryValue;

    /// <summary>Überschrift des Tooltips: Abschnitt und Summe aller Segmente darin (wie im Ringdiagramm für diesen Abschnitt).</summary>
    internal static string PeriodHeader(IReadOnlyList<string> labels, IReadOnlyList<decimal> totals, int index) =>
        index >= 0 && index < labels.Count ? $"{labels[index]} · gesamt {MoneyFormat.Format(totals[index])}" : "";

    /// <summary>Betrag eines Segments; ein Erstattungsüberschuss ist gekennzeichnet, „Weitere“ nennt die enthaltenen Kategorien.</summary>
    internal static string AmountLabel(CategoryTrendSegment segment, decimal amount, int maxNames)
    {
        var text = MoneyFormat.Format(amount) + (amount < 0 ? " (Erstattung)" : "");
        if (!segment.IsOther || segment.OtherNames is not { Count: > 0 } names)
        {
            return text;
        }
        var shown = string.Join(", ", names.Take(maxNames));
        return names.Count > maxNames ? $"{text} ({shown} und {names.Count - maxNames} weitere)" : $"{text} ({shown})";
    }

    /// <summary>„Alle Kategorien“ und alle Kategorien, deren Hauptkategorie zur Richtung gehört.</summary>
    internal static IReadOnlyList<CategoryOption> OptionsFor(CategoryHierarchy hierarchy, CategoryDirection direction) =>
    [
        LookupService.AllCategories,
        .. LookupService.ToOptions(hierarchy, hierarchy.Flatten().Where(c => hierarchy.RootOf(c.Id).Direction == direction)),
    ];

    /// <summary>
    /// Ebene des Ringdiagramms zur gewählten Kategorie: ihre eigene, wenn sie Unterkategorien hat, sonst die ihrer Elternkategorie –
    /// der Ring kann eine einzelne Kategorie nicht aufklappen und zeigt sie so neben ihren Geschwistern.
    /// </summary>
    internal static int? LevelOf(CategoryHierarchy hierarchy, int? categoryId) =>
        IsSingle(hierarchy, categoryId) ? hierarchy.Find(categoryId!.Value)!.ParentId : categoryId;

    /// <summary>Eine Kategorie ohne Unterkategorien ist gewählt: der Verlauf hat nur sie als Segment.</summary>
    internal static bool IsSingle(CategoryHierarchy hierarchy, int? categoryId) =>
        categoryId is { } id && hierarchy.Find(id) is not null && !hierarchy.ChildrenOf(id).Any();

    /// <summary>Unkategorisiertes und „Weitere“ immer grau, damit sie sich nicht mit einer echten Kategorie verwechseln lassen.</summary>
    private static string ColorOf(CategoryTrendSegment segment, int index) =>
        segment.CategoryId is null ? ChartColors.Neutral : ChartColors.ForIndex(segment.Color, index);

    private static (int?, bool, bool) Key(CategoryTrendSegment segment) => (segment.CategoryId, segment.IsDirect, segment.IsOther);
}
