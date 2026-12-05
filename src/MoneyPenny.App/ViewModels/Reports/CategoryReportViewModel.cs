using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

public sealed record CategoryShareRow(CategoryShare Share, string Color, double Percent, bool HigherIsGood = false)
{
    /// <summary>Veränderung zum Vorjahreszeitraum; leer ohne Vergleich oder bei Erstattungsüberschüssen (Prozent wären irreführend).</summary>
    public PeriodComparison? Comparison => Share switch
    {
        { PreviousAmount: { } previous, Amount: >= 0 } when previous > 0 =>
            PeriodComparison.Of(Share.Amount, previous, HigherIsGood, "") is { } c ? c with { Text = c.Text.TrimEnd() } : null,
        { PreviousAmount: 0, Amount: > 0 } => new PeriodComparison("neu", HigherIsGood),
        _ => null,
    };

    public string? ComparisonToolTip => Share is { PreviousAmount: { } previous, Change: { } change }
        ? $"Vorjahreszeitraum: {MoneyFormat.Format(previous)} ({MoneyFormat.Format(change, signed: true)})"
        : null;

    /// <summary>Mehr erstattet als ausgegeben: Das Ringdiagramm kann kein negatives Segment zeigen.</summary>
    public bool IsNetRefund => Share.Amount < 0;

    public string PercentText => IsNetRefund ? "Erstattung" : Percent.ToString("P1", MoneyFormat.Culture);

    public string? PercentToolTip => IsNetRefund ? "Mehr erstattet als ausgegeben – im Diagramm nicht darstellbar" : null;
}

/// <summary>Ausgaben oder Einnahmen nach Kategorie als Ringdiagramm, mit Drill-down in Unterkategorien.</summary>
public sealed partial class CategoryReportViewModel(CashflowReportService reports, AppNavigator navigator, DialogService dialogs)
    : PageViewModel(dialogs)
{
    public static readonly CategoryCrumb AllCategories = new(0, "Alle Kategorien");

    private readonly SliceHighlighter<CategoryShareRow> _highlighter = new();
    private int? _parentId;
    private bool _restoring;

    /// <summary>In einer Unterebene: Schaltfläche für alle Buchungen der übergeordneten Kategorie.</summary>
    [ObservableProperty]
    public partial string? CurrentLevelText { get; set; }

    public DateRange? Period { get; set; }

    /// <summary>Einbezogene Konten; ist es genau eins, zeigt der Sprung zu den Buchungen nur dieses Konto.</summary>
    public ReportAccountScope? Scope { get; set; }

    public ObservableCollection<CategoryShareRow> Rows { get; } = [];
    public ObservableCollection<CategoryCrumb> Crumbs { get; } = [];

    [ObservableProperty]
    public partial bool ShowIncome { get; set; }

    [ObservableProperty]
    public partial decimal Total { get; set; }

    [ObservableProperty]
    public partial ISeries[] Series { get; set; } = [];

    /// <summary>Zeile unter der Maus; ihr Segment wird im Diagramm hervorgehoben.</summary>
    [ObservableProperty]
    public partial CategoryShareRow? HoveredRow { get; set; }

    /// <summary>Hinweis unter der Summe, wenn Erstattungsüberschüsse im Ring fehlen (Ring zeigt nur die positiven Kategorien).</summary>
    [ObservableProperty]
    public partial string? RefundNote { get; set; }

    public string TotalLabel => ShowIncome ? "Einnahmen gesamt" : "Ausgaben gesamt";

    /// <summary>Beim Wechsel der Richtung wieder auf der obersten Ebene beginnen; Zeitraum und Konten behalten die Ebene.</summary>
    private void ResetLevel() => _parentId = null;

    /// <summary>Gesicherte Richtung und Ebene für den Verlauf.</summary>
    public (bool ShowIncome, int? ParentId) CaptureLevel() => (ShowIncome, _parentId);

    /// <summary>Stellt Richtung und Ebene ohne Neuladen und ohne Rücksetzen der Ebene wieder her; geladen wird mit der Seite.</summary>
    public void RestoreLevel(bool showIncome, int? parentId)
    {
        _restoring = true;
        ShowIncome = showIncome;
        _restoring = false;
        _parentId = parentId;
    }

    partial void OnShowIncomeChanged(bool value)
    {
        OnPropertyChanged(nameof(TotalLabel));
        if (_restoring)
        {
            return;
        }
        ResetLevel();
        _ = RunAsync(LoadAsync);
    }

    partial void OnHoveredRowChanged(CategoryShareRow? value) => _highlighter.Highlight(value);

    /// <summary>Klick auf eine Kategorie: Unterkategorien zeigen, wenn es welche gibt – sonst gleich die Buchungen.</summary>
    [RelayCommand]
    private Task DrillDownAsync(CategoryShareRow row)
    {
        if (!row.Share.CanDrillDown)
        {
            ShowTransactions(row);
            return Task.CompletedTask;
        }
        _parentId = row.Share.CategoryId;
        return RunAsync(LoadAsync);
    }

    /// <summary>Buchungen dieser Kategorie (inkl. Unterkategorien) im gewählten Zeitraum auf der Buchungsseite.</summary>
    [RelayCommand]
    private void ShowTransactions(CategoryShareRow row)
    {
        if (Period is { From: { } from, To: { } to })
        {
            navigator.ShowCategoryTransactions(row.Share.CategoryId, from, to, Scope?.SingleAccountId);
        }
    }

    [RelayCommand]
    private void ShowCurrentLevelTransactions()
    {
        if (Period is { From: { } from, To: { } to } && _parentId is { } parentId)
        {
            navigator.ShowCategoryTransactions(parentId, from, to, Scope?.SingleAccountId);
        }
    }

    [RelayCommand]
    private Task NavigateToAsync(CategoryCrumb crumb)
    {
        _parentId = crumb == AllCategories ? null : crumb.Id;
        return RunAsync(LoadAsync);
    }

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }

        var direction = ShowIncome ? CategoryDirection.Income : CategoryDirection.Expense;
        var report = await reports.GetCategoryBreakdownAsync(from, to, direction, _parentId, Scope?.AccountIds);

        var positive = report.Shares.Where(s => s.Amount > 0).ToList();
        var sum = positive.Sum(s => s.Amount);
        var rows = report.Shares
            .Select((s, i) => new CategoryShareRow(s, ColorOf(s, i), sum == 0 || s.Amount <= 0 ? 0 : (double)(s.Amount / sum), HigherIsGood: ShowIncome))
            .ToList();

        Total = report.Total;
        var refunds = report.Shares.Where(s => s.Amount < 0).Sum(s => s.Amount);
        RefundNote = refunds < 0 ? $"davon {refunds.ToString("N2", MoneyFormat.Culture)} € Erstattungen" : null;
        Rows.ReplaceWith(rows);
        Crumbs.ReplaceWith(report.Path.Prepend(AllCategories));
        CurrentLevelText = _parentId is null ? null : $"Alle Buchungen von „{report.Path.LastOrDefault()?.Name}“";
        Series = _highlighter.Build(rows.Where(r => r.Share.Amount > 0), r => Charts.Slice(r.Share.Name, r.Share.Amount, r.Color));
    }

    /// <summary>Unkategorisiertes immer grau, damit es sich nicht mit einer echten Kategorie verwechseln lässt.</summary>
    private static string ColorOf(CategoryShare share, int index) =>
        share.CategoryId is null ? ChartColors.Neutral : ChartColors.ForIndex(share.Color, index);
}
