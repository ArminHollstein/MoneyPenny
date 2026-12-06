using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Navigation;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>
/// Seite „Auswertungen“: hält die Reiter zusammen und verteilt Zeitraum, Konten- und Depotauswahl an die Reiter.
/// Die Reiter laden sich selbst; Fehler zeigt jeder Reiter über seine eigene Basisklasse.
/// </summary>
public sealed partial class ReportsViewModel(
    CashflowReportService cashflowReports,
    AccountService accounts,
    DepotService depotService,
    TransferDetectionService transferDetection,
    EditorLauncher editors,
    AppNavigator navigator,
    CashflowReportViewModel cashflow,
    CategoryReportViewModel categories,
    WealthReportViewModel wealth,
    DepotReportViewModel depots,
    BudgetsViewModel budgets,
    RecurringReportViewModel recurring,
    TaxReportViewModel tax,
    TagReportViewModel tags,
    MoneyFlowReportViewModel moneyFlow,
    DialogService dialogs) : PageViewModel(dialogs), IFilterState
{
    /// <summary>Index des Reiters „Abos &amp; Verträge“ in <c>ReportsPage.xaml</c>.</summary>
    private const int RecurringTab = 5;

    /// <summary>Unterdrückt das Neuladen, während Auswahllisten neu aufgebaut werden.</summary>
    private bool _refreshingScopes;
    private DateRangeFilterViewModel? _period;

    /// <summary>Beim Wiederherstellen vorgemerkt, weil <see cref="RefreshFiltersAsync"/> die Listen neu aufbaut.</summary>
    private string? _pendingScopeLabel;
    private (int? Id, bool Set) _pendingDepot;

    public CashflowReportViewModel Cashflow { get; } = cashflow;
    public TagReportViewModel Tags { get; } = tags;
    public MoneyFlowReportViewModel MoneyFlow { get; } = moneyFlow;
    public CategoryReportViewModel Categories { get; } = categories;
    public WealthReportViewModel Wealth { get; } = wealth;
    public DepotReportViewModel Depots { get; } = depots;
    public BudgetsViewModel Budgets { get; } = budgets;
    public RecurringReportViewModel Recurring { get; } = recurring;
    public TaxReportViewModel Tax { get; } = tax;

    /// <summary>Zeitraum für alle Reiter; beginnt immer mit den letzten 12 Monaten.</summary>
    public DateRangeFilterViewModel Period => _period ??= CreatePeriodFilter();

    public ObservableCollection<ReportAccountScope> AccountScopes { get; } = [];

    /// <summary>„Alle Depots“ und jedes Depot einzeln, für den Reiter Depots.</summary>
    public ObservableCollection<Option<int?>> DepotOptions { get; } = [];

    [ObservableProperty]
    public partial Option<int?>? SelectedDepot { get; set; }

    /// <summary>Einbezogene Konten, z. B. ohne die archivierten gemeinsamen Konten.</summary>
    [ObservableProperty]
    public partial ReportAccountScope? SelectedScope { get; set; }

    /// <summary>Farben für Legende und Tooltip aller Diagramme; wird beim Laden an das aktuelle Theme angepasst.</summary>
    [ObservableProperty]
    public partial ChartTheme Theme { get; set; } = ChartTheme.Current;

    /// <summary>Index des aktiven Reiters: Einnahmen &amp; Ausgaben (0), Kategorien (1), Vermögen (2), Depots (3), Budgets (4), Abos (5), Steuern (6), Tags (7), Geldfluss (8).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAccountScope), nameof(ShowsDepotSelection), nameof(ShowsHints), nameof(ShowsPeriod))]
    public partial int SelectedTab { get; set; }

    /// <summary>Budgets und Steuern gelten für alle Konten, deshalb dort keine Kontenauswahl.</summary>
    public bool ShowsAccountScope => SelectedTab is not (3 or 4 or 6);

    /// <summary>Das Steuerjahr wählt der Reiter selbst.</summary>
    public bool ShowsPeriod => SelectedTab != 6;
    public bool ShowsDepotSelection => SelectedTab == 3;

    /// <summary>Hinweise auf Buchungen ohne Kategorie und unverknüpfte Umbuchungen betreffen nur Einnahmen und Ausgaben.</summary>
    public bool ShowsHints => SelectedTab is 0 or 1;

    /// <summary>Hinweis: Buchungen ohne Kategorie verzerren Fixkosten und Kategorien.</summary>
    [ObservableProperty]
    public partial string? UncategorizedText { get; set; }

    /// <summary>Hinweis: unverknüpfte Umbuchungen zählen doppelt (als Einnahme und als Ausgabe).</summary>
    [ObservableProperty]
    public partial string? PossibleTransfersText { get; set; }

    /// <summary>Hinweis: Umbuchungen und Wertpapierhandel sind nicht in Einnahmen und Ausgaben enthalten.</summary>
    [ObservableProperty]
    public partial string? ExcludedText { get; set; }

    private IReadOnlyList<int> _excludedIds = [];

    /// <summary>Hinweis: Vormerkungen zählen mit, sind aber noch nicht gebucht.</summary>
    [ObservableProperty]
    public partial string? PendingText { get; set; }

    private IReadOnlyList<int> _pendingIds = [];

    [RelayCommand]
    private Task ShowPendingAsync() => navigator.ShowTransactionIdsAsync(_pendingIds, "Vormerkungen im Zeitraum");

    [RelayCommand]
    private Task ShowExcludedAsync() => navigator.ShowTransactionIdsAsync(_excludedIds, "Umbuchungen und Wertpapierhandel im Zeitraum");

    [RelayCommand]
    private void ShowUncategorized()
    {
        if (Period.Range is { From: { } from, To: { } to })
        {
            navigator.ShowCategoryTransactions(null, from, to, SelectedScope?.SingleAccountId);
        }
    }

    [RelayCommand]
    private async Task ReviewTransfersAsync()
    {
        if (Period.Range is { } period && await editors.FindTransfersAsync(period) is { } result)
        {
            Dialogs.ShowSuccess(result.Message,
                navigator.ShowTransactionsAction(result.Ids, $"{result.Ids.Count / 2} verknüpfte Umbuchung(en) von {DateTime.Now:HH:mm} Uhr"));
            await LoadPeriodSectionsAsync(period);
        }
    }

    private sealed record FilterSnapshot(
        int Tab, PeriodSnapshot? Period, string? ScopeLabel, int? DepotId, bool ShowIncome, int? CategoryParentId,
        AllocationView? Allocation, int? TrendCategoryId, TimeGranularity TrendGranularity);

    public object Capture()
    {
        var (showIncome, parentId) = Categories.CaptureLevel();
        var (trendCategoryId, trendGranularity) = Categories.Trend.Capture();
        return new FilterSnapshot(SelectedTab, Period.Capture(), SelectedScope?.Label, SelectedDepot?.Value, showIncome, parentId,
            Wealth.SelectedAllocationView?.Value, trendCategoryId, trendGranularity);
    }

    /// <summary>Für den Sprung von der Depotseite: Reiter Depots mit diesem Depot; die Auswahl setzt das Laden der Seite.</summary>
    public void PrepareDepotReport(int depotId)
    {
        _refreshingScopes = true;
        try
        {
            SelectedTab = 3;
            _pendingDepot = (depotId, true);
        }
        finally
        {
            _refreshingScopes = false;
        }
    }

    /// <summary>
    /// Für den Sprung von der Kachel „Verfügbar“: Reiter „Abos &amp; Verträge“ mit diesem Zeitraum und Konto
    /// (<c>null</c> = alle Konten); die Kontoauswahl setzt das Laden der Seite.
    /// </summary>
    public void PrepareRecurringReport(DateRange period, string? accountName)
    {
        _refreshingScopes = true;
        try
        {
            SelectedTab = RecurringTab;
            Period.Set(period);
            _pendingScopeLabel = accountName ?? ReportAccountScope.AllAccountsLabel;
        }
        finally
        {
            _refreshingScopes = false;
        }
    }

    /// <summary>Lädt nicht selbst neu; Konten- und Depotauswahl setzt <see cref="RefreshFiltersAsync"/> über die vorgemerkten Werte.</summary>
    public void Restore(object snapshot)
    {
        if (snapshot is not FilterSnapshot state)
        {
            return;
        }
        _refreshingScopes = true;
        try
        {
            SelectedTab = state.Tab;
            if (state.Period is { } period)
            {
                Period.Restore(period);
            }
            _pendingScopeLabel = state.ScopeLabel;
            _pendingDepot = (state.DepotId, true);
            Categories.RestoreLevel(state.ShowIncome, state.CategoryParentId);
            Categories.Trend.Restore(state.ShowIncome, state.TrendCategoryId, state.TrendGranularity);
            if (state.Allocation is { } allocation)
            {
                Wealth.SelectedAllocationView = Wealth.AllocationViews.FirstOrDefault(v => v.Value == allocation);
            }
        }
        finally
        {
            _refreshingScopes = false;
        }
    }

    partial void OnSelectedScopeChanged(ReportAccountScope? value)
    {
        if (!_refreshingScopes)
        {
            _ = RunAsync(ReloadForScopeAsync);
        }
    }

    /// <summary>„Alles“ beginnt bei der ersten Einnahme oder Ausgabe der gewählten Konten.</summary>
    private async Task ReloadForScopeAsync()
    {
        Period.Refresh(await cashflowReports.GetFirstIncomeOrExpenseDateAsync(SelectedScope?.AccountIds));
        ReloadPeriod();
    }

    partial void OnSelectedDepotChanged(Option<int?>? value)
    {
        if (!_refreshingScopes && Period.Range is { } period)
        {
            _ = LoadDepotsAsync(period);
        }
    }

    private DateRangeFilterViewModel CreatePeriodFilter()
    {
        var filter = new DateRangeFilterViewModel(new Last12MonthsShortcut());
        filter.Changed += ReloadPeriod;
        return filter;
    }

    private void ReloadPeriod()
    {
        if (!_refreshingScopes && Period.Range is { } period)
        {
            _ = LoadPeriodSectionsAsync(period);
        }
    }

    protected override async Task LoadAsync()
    {
        Theme = ChartTheme.Current;
        await RefreshFiltersAsync();
        var taxLoad = Tax.OnNavigatedToAsync();
        if (Period.Range is { } period)
        {
            await LoadPeriodSectionsAsync(period);
        }
        await taxLoad;
    }

    /// <summary>
    /// Konten- und Depotauswahl neu aufbauen (neue Konten oder Depots) und „Alles“ bis zur ersten Buchung reichen lassen
    /// (nach einem Import).
    /// </summary>
    private async Task RefreshFiltersAsync()
    {
        var previousScope = _pendingScopeLabel ?? SelectedScope?.Label;
        _pendingScopeLabel = null;
        var scopes = ReportAccountScope.Options(await accounts.GetAllAsync(includeArchived: true));
        var previousDepot = _pendingDepot.Set ? _pendingDepot.Id : SelectedDepot?.Value;
        _pendingDepot = default;
        var depots = DepotChoices(await depotService.GetAllAsync());
        _refreshingScopes = true;
        try
        {
            AccountScopes.ReplaceWith(scopes);
            SelectedScope = scopes.FirstOrDefault(s => s.Label == previousScope) ?? scopes[0];
            DepotOptions.ReplaceWith(depots);
            SelectedDepot = depots.FirstOrDefault(d => d.Value == previousDepot) ?? depots[0];
        }
        finally
        {
            _refreshingScopes = false;
        }
        Period.Refresh(await cashflowReports.GetFirstIncomeOrExpenseDateAsync(SelectedScope?.AccountIds));
    }

    private static List<Option<int?>> DepotChoices(IEnumerable<Domain.Investments.Depot> depots) =>
    [
        new(null, "Alle Depots"),
        .. depots.OrderBy(d => d.SortOrder).Select(d => new Option<int?>(d.Id, d.Name)),
    ];

    private Task LoadPeriodSectionsAsync(DateRange period)
    {
        Cashflow.Period = WithoutFutureMonths(period);
        Cashflow.AccountIds = SelectedScope?.AccountIds;
        Cashflow.SingleAccountId = SelectedScope?.SingleAccountId;
        Categories.Period = period;
        Categories.Scope = SelectedScope;
        Categories.Trend.Period = WithoutFutureMonths(period);
        Categories.Trend.StartsAtFirstAmount = Period.SelectedOption.Shortcut is AllShortcut;
        Categories.Trend.Scope = SelectedScope;
        Wealth.Period = UpToToday(period);
        Wealth.AccountIds = SelectedScope?.AccountIds;
        Budgets.Period = WithoutFutureMonths(period);
        Recurring.Period = UpToToday(period);
        Recurring.AccountIds = SelectedScope?.AccountIds;
        Tags.Period = period;
        Tags.Scope = SelectedScope;
        MoneyFlow.Period = UpToToday(period);
        MoneyFlow.Scope = SelectedScope;
        return Task.WhenAll(Cashflow.OnNavigatedToAsync(), Categories.OnNavigatedToAsync(), Categories.Trend.OnNavigatedToAsync(),
            Wealth.OnNavigatedToAsync(), LoadDepotsAsync(period),
            Budgets.OnNavigatedToAsync(), Recurring.OnNavigatedToAsync(), Tags.OnNavigatedToAsync(), MoneyFlow.OnNavigatedToAsync(),
            RunAsync(() => LoadHintsAsync(period)));
    }

    private Task LoadDepotsAsync(DateRange period)
    {
        Depots.Period = UpToToday(period);
        Depots.DepotId = SelectedDepot?.Value;
        return Depots.OnNavigatedToAsync();
    }

    /// <summary>Hinweise, wenn die Zahlen des Zeitraums wahrscheinlich verzerrt sind – mit direktem Weg zur Korrektur.</summary>
    private async Task LoadHintsAsync(DateRange period)
    {
        if (period is not { From: { } from, To: { } to })
        {
            return;
        }
        var scope = SelectedScope?.AccountIds;
        var uncategorized = await cashflowReports.GetUncategorizedAsync(from, to, scope);
        UncategorizedText = uncategorized.Count == 0
            ? null
            : $"{uncategorized.Count} Buchung(en) ohne Kategorie, {MoneyFormat.Format(uncategorized.Expenses)} Ausgaben"
              + (uncategorized.ExpenseShare is { } share ? $" ({MoneyFormat.Percent(share)} aller Ausgaben)" : "")
              + " – sie zählen als variable Ausgaben und fehlen in Fixkosten und Kategorien.";

        var transfers = await transferDetection.CountAsync(period, scope);
        PossibleTransfersText = transfers == 0
            ? null
            : $"{transfers} Buchungspaar(e) zwischen eigenen Konten sehen aus wie Umbuchungen, zählen aber als Einnahme und Ausgabe.";

        var excluded = await cashflowReports.GetExcludedAsync(from, to, scope);
        _excludedIds = excluded.TransactionIds;
        ExcludedText = excluded.IsEmpty ? null : ExcludedBookingsText(excluded);

        var pending = await cashflowReports.GetPendingAsync(from, to, scope);
        _pendingIds = pending.TransactionIds;
        PendingText = pending.Count == 0
            ? null
            : $"Enthält {pending.Count} Vormerkung(en) ({MoneyFormat.Format(pending.Amount, signed: true)}) – feststehend, von der Bank aber noch nicht gebucht.";
    }

    private static string ExcludedBookingsText(ExcludedBookingsSummary excluded)
    {
        var parts = new[]
        {
            ExcludedPart(excluded.TransfersIn, "eingehende Umbuchung(en)", 1),
            ExcludedPart(excluded.TransfersOut, "ausgehende Umbuchung(en)", -1),
            ExcludedPart(excluded.Purchases, "Wertpapierkauf/-käufe", -1),
            ExcludedPart(excluded.Sales, "Wertpapierverkauf/-verkäufe", 1),
        };
        return $"Nicht enthalten, weil weder Einnahme noch Ausgabe: {string.Join(", ", parts.OfType<string>())}.";
    }

    private static string? ExcludedPart(BookingTotal total, string label, int sign) =>
        total.Count == 0 ? null : $"{total.Count} {label} ({MoneyFormat.Format(sign * total.Amount, signed: true)})";

    /// <summary>
    /// Endet höchstens mit dem laufenden Monat: keine leeren Zukunftsmonate im Verlauf, und „Dieses Jahr“ wird mit demselben
    /// Teil des Vorjahres verglichen statt mit dem ganzen.
    /// </summary>
    private static DateRange WithoutFutureMonths(DateRange period)
    {
        var monthEnd = DateConversions.Today.LastOfMonth();
        return period is { From: { } from, To: { } to } && to > monthEnd && from <= monthEnd ? new DateRange(from, monthEnd) : period;
    }

    /// <summary>Stände gibt es nur bis heute – Buchungen mit Datum in der Zukunft sollen das Vermögen nicht schon heute verändern.</summary>
    private static DateRange UpToToday(DateRange period)
    {
        var today = DateConversions.Today;
        return period is { From: { } from, To: { } to } && to > today ? new DateRange(from, today) : period;
    }
}
