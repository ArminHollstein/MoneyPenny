using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Reports;

public enum BudgetState
{
    OnTrack,
    Tight,
    Exceeded,
}

public sealed record BudgetRow(BudgetView View, BudgetState State)
{
    public int Id => View.Status.Budget.Id;
    public decimal Planned => View.Status.Planned;
    public decimal Actual => View.Status.Actual;
    public string Color => View.Color ?? ChartColors.Neutral;

    /// <summary>Für den Fortschrittsbalken, bei 100 % gekappt.</summary>
    public double Progress => Math.Clamp((double)(View.Status.Ratio ?? 0) * 100, 0, 100);

    public string RemainingText => View.Status.IsExceeded
        ? $"{MoneyFormat.Format(-View.Status.Remaining)} überschritten"
        : $"noch {MoneyFormat.Format(View.Status.Remaining)}{PaceText}";

    /// <summary>„60 % ausgegeben bei 40 % des Zeitraums“, solange der Zeitraum läuft.</summary>
    private string PaceText => View.Status is { Ratio: { } ratio, ElapsedRatio: > 0 and < 1 and var elapsed }
        ? $"  ·  {ratio.ToString("P0", MoneyFormat.Culture)} ausgegeben bei {elapsed.ToString("P0", MoneyFormat.Culture)} des Zeitraums"
        : "";
}

/// <summary>Soll/Ist der Budgets im gewählten Zeitraum: Monatsbudgets der berührten Monate gegen die Ausgaben.</summary>
public sealed partial class BudgetsViewModel(BudgetService budgets, EditorLauncher editors, DialogService dialogs) : PageViewModel(dialogs)
{
    public ObservableCollection<BudgetRow> Rows { get; } = [];

    /// <summary>Ausgewerteter Zeitraum, höchstens bis Ende des laufenden Monats.</summary>
    public DateRange? Period { get; set; }

    [ObservableProperty]
    public partial decimal TotalPlanned { get; set; }

    [ObservableProperty]
    public partial decimal TotalActual { get; set; }

    [ObservableProperty]
    public partial string ElapsedText { get; set; } = "";

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }
        var status = await budgets.GetStatusAsync(from, to, DateConversions.Today);
        Rows.ReplaceWith(status.Select(v => new BudgetRow(v, StateOf(v))));
        TotalPlanned = Rows.Sum(r => r.Planned);
        TotalActual = Rows.Sum(r => r.Actual);
        ElapsedText = DescribeElapsed(from, to, DateConversions.Today);
    }

    [RelayCommand]
    private async Task NewBudgetAsync()
    {
        if (await editors.EditBudgetAsync(null, NewBudgetMonth()))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditBudgetAsync(BudgetRow row)
    {
        if (await editors.EditBudgetAsync(row.Id, NewBudgetMonth()))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task DeleteBudgetAsync(BudgetRow row)
    {
        if (await Dialogs.ConfirmAsync("Budget löschen", $"Das Budget für „{row.View.CategoryPath}“ löschen?", "_Löschen", destructive: true))
        {
            await RunAsync(async () =>
            {
                await budgets.DeleteAsync(row.Id);
                await LoadAsync();
            });
        }
    }

    /// <summary>Neue Budgets beginnen im laufenden Monat, liegt der Zeitraum in der Vergangenheit im letzten Monat des Zeitraums.</summary>
    private DateOnly NewBudgetMonth()
    {
        var today = DateConversions.Today;
        return (Period?.To is { } to && to < today ? to : today).FirstOfMonth();
    }

    /// <summary>Grün: im Rahmen des anteiligen Fortschritts; gelb: schneller ausgegeben als die Zeit vergeht; rot: überschritten.</summary>
    private static BudgetState StateOf(BudgetView view) => view.Status switch
    {
        { IsExceeded: true } => BudgetState.Exceeded,
        { IsAheadOfPace: true } => BudgetState.Tight,
        _ => BudgetState.OnTrack,
    };

    private static string DescribeElapsed(DateOnly from, DateOnly to, DateOnly today)
    {
        if (to < today)
        {
            return "Zeitraum abgeschlossen";
        }
        if (from > today)
        {
            return "Zeitraum liegt in der Zukunft";
        }
        var elapsed = (double)(today.DayNumber - from.DayNumber + 1) / (to.DayNumber - from.DayNumber + 1);
        return $"{elapsed.ToString("P0", MoneyFormat.Culture)} des Zeitraums vorbei";
    }
}
