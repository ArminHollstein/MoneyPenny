using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Navigation;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels;

public sealed partial class DepotsViewModel(
    DepotService depots,
    SecurityService securities,
    SecurityTransactionService transactions,
    SavingsPlanService savingsPlans,
    PriceUpdateService priceUpdates,
    PriceHistoryService priceHistory,
    AppSettingsStore settings,
    EditorLauncher editors,
    AppNavigator navigator,
    DialogService dialogs) : PageViewModel(dialogs), IFilterState
{
    public ObservableCollection<DepotCardViewModel> Depots { get; } = [];
    public ObservableCollection<PositionView> Positions { get; } = [];

    /// <summary>Positionen je Art (Aktien, ETFs, Fonds, Anleihen) als aufklappbare Tabellen.</summary>
    public ObservableCollection<PositionGroupViewModel> PositionGroups { get; } = [];

    /// <summary>Eingeklappte Arten; bleiben beim Aktualisieren der Positionen erhalten.</summary>
    private readonly HashSet<SecurityType> _collapsedTypes = [];
    public ObservableCollection<SecurityTransactionRow> Transactions { get; } = [];

    private static readonly IReadOnlyList<Option<SecurityTransactionGroup>> TypeOptions =
    [
        new(SecurityTransactionGroup.Any, "Alle Arten"),
        new(SecurityTransactionGroup.Buy, "Kauf"),
        new(SecurityTransactionGroup.Sell, "Verkauf"),
        new(SecurityTransactionGroup.Dividend, "Dividende / Ausschüttung"),
        new(SecurityTransactionGroup.Fee, "Gebühr"),
        new(SecurityTransactionGroup.Tax, "Steuer / Vorabpauschale"),
        new(SecurityTransactionGroup.Delivery, "Ein-/Auslieferung"),
        new(SecurityTransactionGroup.Split, "Split"),
    ];

    /// <summary>Alle Transaktionen des gewählten Depots; <see cref="Transactions"/> ist der nach den Filtern sichtbare Teil.</summary>
    private IReadOnlyList<SecurityTransactionRow> _transactionRows = [];

    private DateRangeFilterViewModel? _transactionPeriod;
    private bool _updatingTransactionFilters;

    /// <summary>Reiter unter den Depotkarten (Positionen, Buchungen …); wird nur für den Verlauf gemerkt.</summary>
    [ObservableProperty]
    public partial int SelectedTabIndex { get; set; }

    /// <summary>Zeitraum der Transaktionsliste; beginnt mit „Alles“.</summary>
    public DateRangeFilterViewModel TransactionPeriod => _transactionPeriod ??= CreateTransactionPeriod();

    public IReadOnlyList<Option<SecurityTransactionGroup>> TypeFilterOptions => TypeOptions;

    /// <summary>„Alle Wertpapiere“ und die Wertpapiere, zu denen das Depot Transaktionen hat.</summary>
    public ObservableCollection<Option<int?>> SecurityFilterOptions { get; } = [];

    [ObservableProperty]
    public partial Option<int?>? SelectedSecurityFilter { get; set; }

    [ObservableProperty]
    public partial Option<SecurityTransactionGroup> SelectedTypeFilter { get; set; } = TypeOptions[0];

    [ObservableProperty]
    public partial string TransactionCountText { get; set; } = "";
    public ObservableCollection<SavingsPlanRow> SavingsPlans { get; } = [];
    public ObservableCollection<SecurityRow> Securities { get; } = [];
    public ObservableCollection<TaxExemptionRow> Exemptions { get; } = [];
    public IReadOnlyList<int> Years { get; } = Enumerable.Range(DateTime.Today.Year - 5, 6).Reverse().ToList();

    public bool CanUpdatePrices => priceUpdates.HasProviders;

    /// <summary>Kursverlauf der in „Positionen“ ausgewählten Position.</summary>
    public PriceChartViewModel PriceChart { get; } = new();

    /// <summary>Wertverlauf einer Positionsgruppe; ersetzt den Kursverlauf, solange er offen ist.</summary>
    public GroupValueChartViewModel GroupChart { get; } = new();

    /// <summary>Depot, zu dem der offene Gruppenverlauf gehört – beim Wechsel des Depots schließt er sich.</summary>
    private int? _groupChartDepotId;

    /// <summary>Kursverlauf-Bereich unter der Tabelle: nur mit Positionen und solange kein Gruppenverlauf offen ist.</summary>
    public bool ShowsPriceChart => Positions.Count > 0 && !GroupChart.HasGroup;

    [ObservableProperty]
    public partial PositionView? SelectedPosition { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(Summary), nameof(IrrText), nameof(SimpleReturnText), nameof(MissingPricesText), nameof(TimeWeightedText), nameof(TerCostText), nameof(ReturnToolTip), nameof(RealizedToolTip))]
    public partial DepotCardViewModel? SelectedDepot { get; set; }

    [ObservableProperty]
    public partial bool ShowArchived { get; set; }

    partial void OnShowArchivedChanged(bool value)
    {
        if (!_restoring)
        {
            _ = RunAsync(LoadAsync);
        }
    }

    [ObservableProperty]
    public partial decimal TotalValue { get; set; }

    [ObservableProperty]
    public partial decimal TotalGain { get; set; }

    /// <summary>Gesamtwert zu den jeweils vorigen Kursen – Vergleich nach dem Aktualisieren.</summary>
    private decimal _previousTotalValue;

    [ObservableProperty]
    public partial bool HasDepots { get; set; } = true;

    [ObservableProperty]
    public partial int ExemptionYear { get; set; } = DateTime.Today.Year;

    public bool HasSelection => SelectedDepot is not null;
    public DepotSummary? Summary => SelectedDepot?.Summary;
    public string IrrText => MoneyFormat.Percent(Summary?.Irr);
    public string SimpleReturnText => MoneyFormat.Percent(Summary?.SimpleReturn);

    /// <summary>„zeitgewichtet 6,8 % p. a.“ bzw. ohne „p. a.“ unter einem Jahr; leer bei lückenhafter Kurshistorie.</summary>
    public string? TimeWeightedText => TimeWeightedTexts.Describe(Summary?.TimeWeighted);

    /// <summary>„TER ≈ 42,00 € / Jahr“ aus Depotwert × erfasster TER; leer, solange keine TER erfasst ist.</summary>
    public string? TerCostText => Summary is { HasTerCosts: true } s ? $"TER ≈ {MoneyFormat.Format(s.AnnualTerCosts)} / Jahr" : null;

    public IReadOnlyList<BreakdownRow> ReturnToolTip =>
        DepotToolTips.Return(Summary?.Irr, Summary?.SimpleReturn, Summary?.TimeWeighted);

    public IReadOnlyList<BreakdownRow> RealizedToolTip => Summary is { } s
        ? DepotToolTips.Realized(s.RealizedGain, s.Fees, s.HasTerCosts ? s.AnnualTerCosts : null, s.PositionsWithoutTer)
        : [];

    public string? MissingPricesText => Summary?.PositionsWithoutPrice is > 0 and var n
        ? $"{n} Position(en) ohne Kurs – bewertet mit dem Einstand. Kurs über „Kurs erfassen“ nachtragen."
        : null;

    protected override async Task LoadAsync()
    {
        var selectedId = _pendingDepotId ?? SelectedDepot?.Id;
        _pendingDepotId = null;
        var summaries = await depots.GetSummariesAsync(DateConversions.Today, ShowArchived);
        Depots.Clear();
        foreach (var summary in summaries)
        {
            Depots.Add(new DepotCardViewModel(summary));
        }
        HasDepots = Depots.Count > 0;

        var active = summaries.Where(s => !s.Depot.IsArchived).ToList();
        TotalValue = active.Sum(s => s.MarketValue);
        TotalGain = active.Sum(s => s.UnrealizedGain);
        _previousTotalValue = active.Sum(s => s.PreviousMarketValue);

        await LoadSecuritiesAsync();
        await LoadExemptionsAsync();
        await SelectAsync(Depots.FirstOrDefault(d => d.Id == selectedId) ?? Depots.FirstOrDefault());
    }

    [RelayCommand]
    private Task SelectDepotAsync(DepotCardViewModel depot) => RunAsync(() => SelectAsync(depot));

    partial void OnExemptionYearChanged(int value)
    {
        if (!_restoring)
        {
            _ = RunAsync(LoadExemptionsAsync);
        }
    }

    private bool _restoring;

    /// <summary>Beim Wiederherstellen vorgemerkt; <see cref="LoadAsync"/> baut die Listen neu auf und wählt darüber wieder aus.</summary>
    private int? _pendingDepotId;
    private int? _pendingPositionId;
    private (int? Id, bool Set) _pendingSecurityFilter;

    private sealed record FilterSnapshot(
        bool ShowArchived, int? DepotId, int? PositionSecurityId, PeriodSnapshot? Period, int? SecurityFilterId,
        SecurityTransactionGroup Type, int ExemptionYear, int SelectedTabIndex);

    public object Capture() => new FilterSnapshot(
        ShowArchived, SelectedDepot?.Id, SelectedPosition?.Security.Id, TransactionPeriod.Capture(),
        SelectedSecurityFilter?.Value, SelectedTypeFilter.Value, ExemptionYear, SelectedTabIndex);

    /// <summary>Lädt nicht selbst neu; Depot, Position und Wertpapierfilter wählt <see cref="LoadAsync"/> über die vorgemerkte Id wieder aus.</summary>
    public void Restore(object snapshot)
    {
        if (snapshot is not FilterSnapshot state)
        {
            return;
        }
        _restoring = true;
        _updatingTransactionFilters = true;
        try
        {
            ShowArchived = state.ShowArchived;
            ExemptionYear = state.ExemptionYear;
            SelectedTabIndex = state.SelectedTabIndex;
            _pendingDepotId = state.DepotId;
            _pendingPositionId = state.PositionSecurityId;
            _pendingSecurityFilter = (state.SecurityFilterId, true);
            SelectedTypeFilter = TypeOptions.FirstOrDefault(o => o.Value == state.Type) ?? TypeOptions[0];
            if (state.Period is { } period)
            {
                TransactionPeriod.Restore(period);
            }
        }
        finally
        {
            _updatingTransactionFilters = false;
            _restoring = false;
        }
    }

    /// <param name="depot">Depot-Karte, auf der importiert wurde; <c>null</c> (z. B. aus der Sparplan-Ausführung) = gewähltes Depot.</param>
    [RelayCommand]
    private async Task ImportDocumentsAsync(DepotCardViewModel? depot = null)
    {
        if (!HasDepots)
        {
            Dialogs.ShowInfo("Erst ein Depot anlegen", "Lege zuerst ein Depot mit Verrechnungskonto an.");
            return;
        }
        if (Dialogs.AskOpenFiles("Belege importieren", "PDF-Belege (*.pdf)|*.pdf") is { Count: > 0 } paths)
        {
            await ImportDocumentFilesAsync(paths, (depot ?? SelectedDepot)?.Id);
        }
    }

    /// <summary>Importvorschau für die angegebenen PDF-Belege, z. B. aus „Öffnen mit“.</summary>
    public async Task ImportDocumentFilesAsync(IReadOnlyList<string> paths) => await ImportDocumentFilesAsync(paths, SelectedDepot?.Id);

    private async Task ImportDocumentFilesAsync(IReadOnlyList<string> paths, int? depotId)
    {
        if (await editors.ImportSecurityDocumentsAsync(paths, depotId) is { } result)
        {
            if (result.HasErrors)
            {
                Dialogs.ShowWarning("Import mit Hinweisen", result.Message);
            }
            else
            {
                Dialogs.ShowSuccess(result.Message);
            }
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task NewDepotAsync()
    {
        if (await editors.EditDepotAsync(null))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditDepotAsync(DepotCardViewModel depot)
    {
        if (await editors.EditDepotAsync(depot.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task ToggleArchiveDepotAsync(DepotCardViewModel depot)
    {
        if (!depot.IsArchived && depot.MarketValue != 0
            && !await Dialogs.ConfirmAsync("Depot archivieren",
                $"„{depot.Name}“ hat noch einen Wert von {MoneyFormat.Format(depot.MarketValue)}. Trotzdem archivieren? "
                + "Archivierte Depots erscheinen nicht mehr in den Auswertungen und in dieser Gesamtsumme.",
                "A_rchivieren"))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await depots.SetArchivedAsync(depot.Id, !depot.IsArchived);
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteDepotAsync(DepotCardViewModel depot)
    {
        if (!await Dialogs.ConfirmAsync("Depot löschen", $"„{depot.Name}“ löschen? Das geht nur, solange es keine Transaktionen enthält.",
                "_Löschen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await depots.DeleteAsync(depot.Id);
            SelectedDepot = null;
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task NewTransactionAsync(DepotCardViewModel depot)
    {
        if (await editors.EditSecurityTransactionAsync(null, depotId: depot.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditTransactionAsync(SecurityTransactionRow? row)
    {
        if (row is not null && await editors.EditSecurityTransactionAsync(row.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task DeleteTransactionAsync(SecurityTransactionRow? row)
    {
        if (row is null || !await Dialogs.ConfirmAsync("Transaktion löschen",
                $"{row.Date:dd.MM.yyyy} · {row.TypeText} · {row.SecurityName}\n\nDie zugehörige Buchung auf dem Verrechnungskonto wird mit gelöscht.",
                "_Löschen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await transactions.DeleteAsync(row.Id);
            await LoadAsync();
        });
    }

    [RelayCommand]
    private Task BuyAsync(PositionView position) => TradeAsync(position, SecurityTransactionType.Buy);

    [RelayCommand]
    private Task SellAsync(PositionView position) => TradeAsync(position, SecurityTransactionType.Sell);

    [RelayCommand]
    private async Task EnterPriceAsync(Security security)
    {
        if (await editors.EditPriceAsync(security.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task NewSecurityAsync()
    {
        if (await editors.EditSecurityAsync(null) is not null)
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditSecurityAsync(SecurityRow row)
    {
        if (await editors.EditSecurityAsync(row.Security.Id) is not null)
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task DeleteSecurityAsync(SecurityRow row)
    {
        if (await Dialogs.ConfirmAsync("Wertpapier löschen", $"„{row.Security.Name}“ samt Kurshistorie löschen?", "_Löschen", destructive: true))
        {
            await RunAsync(async () =>
            {
                await securities.DeleteAsync(row.Security.Id);
                await LoadAsync();
            });
        }
    }

    [RelayCommand]
    private async Task UpdatePricesAsync()
    {
        if (!await EnsureOnlinePricesAllowedAsync())
        {
            return;
        }
        await RunAsync(async () =>
        {
            var result = await priceUpdates.UpdateAllAsync();
            await LoadAsync();
            var message = $"{result.Saved} Kurs(e) von {priceUpdates.ProviderNames} aktualisiert. {TotalValueChangeText()}";
            if (result.NotFound.Count > 0)
            {
                Dialogs.ShowInfo("Kurse aktualisiert",
                    $"{message} Ohne Kurs geblieben (dort nicht gehandelt oder nicht erreichbar): {string.Join(", ", result.NotFound)}. "
                    + "Diese Kurse bitte von Hand erfassen.");
            }
            else
            {
                Dialogs.ShowSuccess(message);
            }
        });
    }

    /// <summary>„Depotwert 52.310,00 € (+1,2 % / +620,00 € gegenüber den vorigen Kursen).“</summary>
    private string TotalValueChangeText()
    {
        var change = TotalValue - _previousTotalValue;
        var percent = _previousTotalValue == 0 ? null : (decimal?)(change / _previousTotalValue);
        var sign = change > 0 ? "+" : "";
        return $"Depotwert {MoneyFormat.Format(TotalValue)} ({sign}{MoneyFormat.Percent(percent)} / {MoneyFormat.Format(change, signed: true)} gegenüber den vorigen Kursen).";
    }

    partial void OnSelectedPositionChanged(PositionView? value)
    {
        if (value is not null)
        {
            CloseGroupChart();
        }
        _ = RunAsync(LoadPriceChartAsync);
    }

    /// <summary>
    /// Schließt Kurs- und Gruppenverlauf; der Bereich schrumpft auf seinen Hinweis und die Tabelle bekommt den Platz zurück.
    /// </summary>
    [RelayCommand]
    private void CloseChart()
    {
        SelectedPosition = null;
        CloseGroupChart();
    }

    [RelayCommand]
    private Task ShowGroupChartAsync(PositionGroupViewModel group) => RunAsync(() => LoadGroupChartAsync(group.Type));

    /// <summary>Auswertungen → Depots mit diesem Depot: Wertverlauf des ganzen Depots, Dividenden und Rendite.</summary>
    [RelayCommand]
    private void OpenDepotReport()
    {
        if (SelectedDepot is { } depot)
        {
            navigator.ShowDepotReport(depot.Id);
        }
    }

    private async Task LoadGroupChartAsync(SecurityType type)
    {
        if (SelectedDepot is not { } depot || PositionGroups.FirstOrDefault(g => g.Type == type) is not { } group)
        {
            CloseGroupChart();
            return;
        }
        SelectedPosition = null;
        GroupChart.Show(type, await depots.GetGroupHistoryAsync(depot.Id, type), group.Share);
        _groupChartDepotId = depot.Id;
        OnPropertyChanged(nameof(ShowsPriceChart));
    }

    private void CloseGroupChart()
    {
        GroupChart.Clear();
        _groupChartDepotId = null;
        OnPropertyChanged(nameof(ShowsPriceChart));
    }

    private async Task LoadPriceChartAsync()
    {
        if (SelectedPosition is { } position && SelectedDepot is { } depot)
        {
            PriceChart.Show(position, await depots.GetPriceChartAsync(depot.Id, position.Security.Id));
        }
        else
        {
            PriceChart.Show(null, null);
        }
    }

    public bool CanLoadPriceHistory => priceHistory.HasProviders;

    /// <summary>Tageskurse ab dem ersten Kauf je Wertpapier nachladen – für Vermögensverlauf und Depot-Auswertung.</summary>
    [RelayCommand]
    private async Task LoadPriceHistoryAsync()
    {
        if (!await EnsureOnlinePricesAllowedAsync())
        {
            return;
        }
        await RunAsync(async () =>
        {
            var result = await priceHistory.LoadAsync();
            var message = $"{result.Added:N0} Tageskurs(e) für {result.Securities} Wertpapier(e) geladen.";
            if (result.NotFound.Count > 0)
            {
                Dialogs.ShowInfo("Kurshistorie geladen",
                    $"{message} Ohne Kurse geblieben (bei {priceUpdates.ProviderNames} nicht gehandelt oder nicht erreichbar): "
                    + $"{string.Join(", ", result.NotFound)}.");
            }
            else
            {
                Dialogs.ShowSuccess(message);
            }
            await LoadAsync();
        });
    }

    /// <summary>Einmalige Einwilligung: Beim Kursabruf verlassen erstmals Daten (die ISINs) den PC.</summary>
    private async Task<bool> EnsureOnlinePricesAllowedAsync()
    {
        if (settings.Current.OnlinePricesAllowed)
        {
            return true;
        }
        if (!await Dialogs.ConfirmAsync("Kurse online abrufen",
                $"Für die aktuellen Kurse fragt MoneyPenny bei {priceUpdates.ProviderNames} nach. Dabei werden die ISINs deiner Wertpapiere "
                + "übertragen – keine Stückzahlen, Beträge oder Kontodaten. Alles andere bleibt auf diesem PC.\n\n"
                + "Die Erlaubnis lässt sich unter Einstellungen → Sicherheit wieder entziehen.",
                "Erlauben und abrufen"))
        {
            return false;
        }
        settings.Current.OnlinePricesAllowed = true;
        settings.Save();
        return true;
    }

    [RelayCommand]
    private async Task NewSavingsPlanAsync()
    {
        if (SelectedDepot is { } depot && await editors.EditSavingsPlanAsync(depot.Id, null))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditSavingsPlanAsync(SavingsPlanRow row)
    {
        if (await editors.EditSavingsPlanAsync(row.View.Plan.DepotId, row.View))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task DeleteSavingsPlanAsync(SavingsPlanRow row)
    {
        if (await Dialogs.ConfirmAsync("Sparplan löschen", $"Sparplan für „{row.SecurityName}“ löschen? Bereits erfasste Käufe bleiben erhalten.",
                "_Löschen", destructive: true))
        {
            await RunAsync(async () =>
            {
                await savingsPlans.DeleteAsync(row.View.Plan.Id);
                await LoadAsync();
            });
        }
    }

    /// <summary>Offenen Termin zuordnen, als nicht ausgeführt markieren oder die fehlende Abrechnung importieren.</summary>
    [RelayCommand]
    private async Task ResolveExecutionAsync(DueExecution execution)
    {
        var (saved, importRequested) = await editors.ResolveSavingsPlanExecutionAsync(execution.Plan, execution.Date);
        if (importRequested)
        {
            await ImportDocumentsAsync();
        }
        else if (saved)
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private Task LinkAllExecutionsAsync(SavingsPlanRow row) => RunAsync(async () =>
    {
        var count = await savingsPlans.LinkAllSuggestedAsync(row.View.Plan.Id, DateConversions.Today);
        Dialogs.ShowSuccess($"{count} Kauf/Käufe dem Sparplan „{row.SecurityName}“ zugeordnet.");
        await LoadAsync();
    });

    [RelayCommand]
    private Task UndoSkipAsync(SkippedExecution skipped) => RunAsync(async () =>
    {
        await savingsPlans.SetSkippedAsync(skipped.Plan.Plan.Id, skipped.Date, skipped: false);
        await LoadAsync();
    });

    [RelayCommand]
    private Task SaveExemptionAsync(TaxExemptionRow row) => RunAsync(async () =>
    {
        var amount = AmountParser.ParseOrNull(row.AmountText) ?? throw new DomainException("Bitte einen gültigen Betrag eingeben.");
        await savingsPlans.SaveExemptionAsync(row.View.BankId, ExemptionYear, amount);
        Dialogs.ShowSuccess($"Freistellungsauftrag {row.BankName} {ExemptionYear} gespeichert.");
        await LoadExemptionsAsync();
    });

    private async Task TradeAsync(PositionView position, SecurityTransactionType type)
    {
        if (SelectedDepot is not { } depot)
        {
            return;
        }
        var template = new SecurityTransactionDraft(null, depot.Id, position.Security.Id, type, DateConversions.Today,
            type == SecurityTransactionType.Sell ? position.State.Quantity : 0, position.Price ?? 0, 0, 0, 0, null, null, null);
        if (await editors.EditSecurityTransactionAsync(null, template))
        {
            await RunAsync(LoadAsync);
        }
    }

    partial void OnSelectedSecurityFilterChanged(Option<int?>? value) => ApplyTransactionFilter();
    partial void OnSelectedTypeFilterChanged(Option<SecurityTransactionGroup> value) => ApplyTransactionFilter();

    [RelayCommand]
    private void ResetTransactionFilters()
    {
        _updatingTransactionFilters = true;
        SelectedSecurityFilter = SecurityFilterOptions.FirstOrDefault();
        SelectedTypeFilter = TypeOptions[0];
        TransactionPeriod.Reset();
        _updatingTransactionFilters = false;
        ApplyTransactionFilter();
    }

    private DateRangeFilterViewModel CreateTransactionPeriod()
    {
        var period = new DateRangeFilterViewModel(new AllShortcut());
        period.Changed += ApplyTransactionFilter;
        return period;
    }

    /// <summary>Lädt die Transaktionen des Depots und baut die Auswahl der Wertpapiere neu auf; die Filter bleiben erhalten, soweit sie noch passen.</summary>
    private async Task LoadTransactionsAsync(DepotCardViewModel depot)
    {
        _transactionRows = (await transactions.GetAllAsync(depot.Id)).Select(t => new SecurityTransactionRow(t)).ToList();
        var previousSecurity = _pendingSecurityFilter.Set ? _pendingSecurityFilter.Id : SelectedSecurityFilter?.Value;
        _pendingSecurityFilter = default;
        var options = new List<Option<int?>> { new(null, "Alle Wertpapiere") };
        options.AddRange(_transactionRows.Where(r => r.Transaction.SecurityId is not null)
            .GroupBy(r => r.Transaction.SecurityId!.Value)
            .Select(g => new Option<int?>(g.Key, g.First().SecurityName))
            .OrderBy(o => o.Label, StringComparer.CurrentCultureIgnoreCase));

        _updatingTransactionFilters = true;
        SecurityFilterOptions.ReplaceWith(options);
        SelectedSecurityFilter = options.FirstOrDefault(o => o.Value == previousSecurity) ?? options[0];
        TransactionPeriod.Refresh(_transactionRows.Count == 0 ? null : _transactionRows.Min(r => r.Date));
        _updatingTransactionFilters = false;
        ApplyTransactionFilter();
    }

    private void ApplyTransactionFilter()
    {
        if (_updatingTransactionFilters || TransactionPeriod.Range is not { } range)
        {
            return;
        }
        var filter = new SecurityTransactionFilter(range, SelectedSecurityFilter?.Value, SelectedTypeFilter.Value);
        Transactions.ReplaceWith(_transactionRows.Where(r => filter.Matches(r.Transaction)));
        TransactionCountText = Transactions.Count == _transactionRows.Count
            ? $"{Transactions.Count} Transaktionen"
            : $"{Transactions.Count} von {_transactionRows.Count} Transaktionen";
    }

    private async Task RefreshGroupChartAsync(DepotCardViewModel depot)
    {
        if (GroupChart.Type is { } type && depot.Id == _groupChartDepotId)
        {
            await LoadGroupChartAsync(type);
        }
        else
        {
            CloseGroupChart();
        }
    }

    private async Task SelectAsync(DepotCardViewModel? depot)
    {
        foreach (var card in Depots)
        {
            card.IsSelected = card == depot;
        }
        var selectedSecurityId = _pendingPositionId ?? SelectedPosition?.Security.Id;
        _pendingPositionId = null;
        SelectedDepot = depot;
        Positions.Clear();
        PositionGroups.Clear();
        Transactions.Clear();
        _transactionRows = [];
        SavingsPlans.Clear();
        if (depot is null)
        {
            TransactionCountText = "";
            CloseGroupChart();
            return;
        }

        foreach (var position in depot.Summary.Positions)
        {
            Positions.Add(position);
        }
        foreach (var group in PositionGroupViewModel.Build(Positions, depot.MarketValue, _collapsedTypes))
        {
            PositionGroups.Add(group);
        }
        // Nach dem Aktualisieren dieselbe Position bzw. Gruppe wieder zeigen, damit der Verlauf stehen bleibt.
        SelectedPosition = Positions.FirstOrDefault(p => p.Security.Id == selectedSecurityId);
        await RefreshGroupChartAsync(depot);
        await LoadTransactionsAsync(depot);
        foreach (var plan in await savingsPlans.GetAllAsync(depot.Id, DateConversions.Today))
        {
            SavingsPlans.Add(new SavingsPlanRow(plan));
        }
    }

    private async Task LoadSecuritiesAsync()
    {
        var prices = await securities.GetLatestPricesAsync(DateConversions.Today);
        Securities.Clear();
        foreach (var security in await securities.GetAllAsync())
        {
            Securities.Add(new SecurityRow(security, prices.GetValueOrDefault(security.Id)));
        }
    }

    private async Task LoadExemptionsAsync()
    {
        Exemptions.Clear();
        foreach (var exemption in await savingsPlans.GetExemptionsAsync(ExemptionYear))
        {
            Exemptions.Add(new TaxExemptionRow(exemption));
        }
    }
}
