using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.App.Views.Pages;
using MoneyPenny.Application.Counterparties;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Navigation;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Application.Transactions.Search;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Counterparties;
using MoneyPenny.Domain.Transactions;
using Wpf.Ui;

namespace MoneyPenny.App.ViewModels;

/// <summary>Zeile der Syntaxhilfe: Kennungen, was sie durchsuchen, Beispiel.</summary>
public sealed record SearchHelpRow(string Keys, string Description, string Example);

/// <summary>Filter auf das Änderungsdatum (nicht das Buchungsdatum); Treffer werden nach Änderung sortiert.</summary>
public enum ChangedFilter
{
    Any,

    /// <summary>Heute angelegt oder geändert.</summary>
    Today,

    /// <summary>In den letzten 7 Tagen angelegt oder geändert.</summary>
    Last7Days,
}

public sealed partial class TransactionsViewModel : PageViewModel, IFilterState
{
    private readonly TransactionService _transactions;
    private readonly ReceiptService _receipts;
    private readonly SecurityTransactionService _depotTransactions;
    private readonly INavigationService _navigation;
    private readonly LookupService _lookup;
    private readonly EditorLauncher _editors;
    private readonly CounterpartyLinkService _counterpartyLinks;
    private readonly CashflowReportService _reports;
    private readonly SearchCompletionService _searchCompletion;
    private readonly DispatcherTimer _searchDebounce;
    private bool _suppressReload;

    public TransactionsViewModel(TransactionService transactions, SecurityTransactionService depotTransactions, LookupService lookup,
        EditorLauncher editors, CashflowReportService reports, INavigationService navigation, DialogService dialogs,
        CounterpartyLinkService counterpartyLinks, SearchCompletionService searchCompletion, ReceiptService receipts)
        : base(dialogs)
    {
        _receipts = receipts;
        _searchCompletion = searchCompletion;
        _counterpartyLinks = counterpartyLinks;
        _navigation = navigation;
        _transactions = transactions;
        _depotTransactions = depotTransactions;
        _lookup = lookup;
        _editors = editors;
        _reports = reports;
        _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _searchDebounce.Tick += (_, _) =>
        {
            _searchDebounce.Stop();
            _ = ReloadAsync();
        };
        Period.Changed += ReloadUnlessSuppressed;
        SetInitialFilters();
        SelectedItems.CollectionChanged += (_, _) => OnSelectionChanged();
    }

    /// <summary>Ohne Neuladen: Die Filter sind dabei erst teilweise gesetzt, und <see cref="LoadAsync"/> lädt beim ersten Aufruf ohnehin.</summary>
    private void SetInitialFilters()
    {
        _suppressReload = true;
        try
        {
            SelectedType = TypeOptions[0];
            ChangedWithin = ChangedOptions[0];
            SelectedAccount = LookupService.AllAccounts;
            SelectedCategory = LookupService.AllCategories;
        }
        finally
        {
            _suppressReload = false;
        }
    }

    private void OnSelectionChanged()
    {
        SelectionCount = SelectedItems.Count;
        DeleteCommand.NotifyCanExecuteChanged();
        AssignCategoryCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Markiert nach dem Neuladen wieder dieselben Buchungen (die Liste enthält dann neue Objekte).</summary>
    private void RestoreSelection(IReadOnlySet<int> ids)
    {
        SelectedItems.Clear();
        foreach (var item in Items.Where(i => ids.Contains(i.Id)))
        {
            SelectedItems.Add(item);
        }
    }

    /// <summary>Zeitraum nach Buchungsdatum; beginnt immer mit dem laufenden Monat.</summary>
    public DateRangeFilterViewModel Period { get; } = new(new ThisMonthShortcut());

    public IReadOnlyList<Option<ChangedFilter>> ChangedOptions { get; } =
    [
        new(ChangedFilter.Any, "Geändert: beliebig"),
        new(ChangedFilter.Today, "Geändert: heute"),
        new(ChangedFilter.Last7Days, "Geändert: letzte 7 Tage"),
    ];

    public IReadOnlyList<Option<TransactionType?>> TypeOptions { get; } =
    [
        new(null, "Art: alle"),
        new(TransactionType.Income, "Einnahmen"),
        new(TransactionType.Expense, "Ausgaben"),
        new(TransactionType.Transfer, "Umbuchungen"),
        new(TransactionType.SecurityTrade, "Wertpapiere"),
        new(TransactionType.Valuation, "Wertentwicklung"),
    ];

    /// <summary>Nur bestimmte Buchungen, z. B. aus einer Meldung („3 Buchungen kategorisiert“ → Anzeigen).</summary>
    private IReadOnlySet<int>? _idFilter;

    /// <summary>Beschreibung des Filters auf bestimmte Buchungen; <c>null</c>, wenn keiner aktiv ist.</summary>
    [ObservableProperty]
    public partial string? IdFilterText { get; set; }

    public ObservableCollection<AccountOption> Accounts { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<TransactionListItem> Items { get; } = [];

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    /// <summary>Warum der Suchtext nicht gelesen werden kann; <c>null</c>, wenn er gültig ist. Die Liste bleibt dann unverändert.</summary>
    [ObservableProperty]
    public partial string? SearchError { get; set; }

    /// <summary>Werte für die Autovervollständigung im Suchfeld (Kategorien, Tags, Konten …), bei jedem Laden aktualisiert.</summary>
    [ObservableProperty]
    public partial ISearchCompletionData? SearchSuggestions { get; set; }

    /// <summary>Kennungen für die Syntaxhilfe am Suchfeld, aus denselben Feldern wie die Suche.</summary>
    public IReadOnlyList<SearchHelpRow> SearchHelp { get; } = SearchFields.All
        .Select(f => new SearchHelpRow(f.KeyLabel, f.Description, f.Example))
        .ToList();

    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    [ObservableProperty]
    public partial Option<ChangedFilter> ChangedWithin { get; set; }

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial bool OnlyUncategorized { get; set; }

    [ObservableProperty]
    public partial Option<TransactionType?> SelectedType { get; set; }

    /// <summary>Betrag von/bis ohne Vorzeichen; leer oder nicht lesbar heißt „keine Grenze“.</summary>
    [ObservableProperty]
    public partial string? MinAmountText { get; set; }

    [ObservableProperty]
    public partial string? MaxAmountText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial TransactionListItem? SelectedItem { get; set; }

    /// <summary>Alle markierten Buchungen (Strg/Umschalt-Klick); vom DataGrid über <c>SelectedItemsSync</c> gefüllt.</summary>
    public ObservableCollection<TransactionListItem> SelectedItems { get; } = [];

    [ObservableProperty]
    public partial int SelectionCount { get; set; }

    [ObservableProperty]
    public partial CashflowSummary Summary { get; set; }

    [ObservableProperty]
    public partial int Count { get; set; }

    [ObservableProperty]
    public partial bool ShowRunningBalance { get; set; }

    /// <summary>Angezeigte Buchungen enthalten beschädigte Umlaute (U+FFFD).</summary>
    [ObservableProperty]
    public partial bool HasDamagedText { get; set; }

    [RelayCommand]
    private async Task SearchAndReplaceAsync()
    {
        var initialSearch = SearchQuery.IsPlainText(SearchText) ? SearchText : null;
        var changed = _editors.SearchAndReplace(Items.Select(i => i.Id).ToList(), initialSearch);
        if (changed is { } count)
        {
            Dialogs.ShowSuccess(count == 0 ? "Keine Buchung enthielt den Suchtext." : $"{count} Buchung(en) geändert.");
            await ReloadAsync();
        }
    }

    [RelayCommand]
    private async Task RepairUmlautsAsync()
    {
        if (await _editors.RepairUmlautsInTransactionsAsync() is { } message)
        {
            Dialogs.ShowSuccess(message);
            await ReloadAsync();
        }
    }

    /// <summary>Setzt Filter für die nächste Anzeige, z. B. "Buchungen dieses Kontos" von der Kontenseite.</summary>
    public void PrepareFilter(int? accountId, bool onlyUncategorized)
    {
        _suppressReload = true;
        _idFilter = null;
        IdFilterText = null;
        _pendingAccountId = accountId;
        SearchText = null;
        SelectedCategory = LookupService.AllCategories;
        OnlyUncategorized = onlyUncategorized;
        ClearTypeAndAmount();
        ChangedWithin = ChangedOptions[0];
        if (onlyUncategorized || accountId is not null)
        {
            Period.Set(new AllShortcut());
        }
        _suppressReload = false;
    }

    /// <summary>
    /// Buchungen einer Kategorie (inkl. Unterkategorien) im Zeitraum, aus allen Konten oder <paramref name="accountId"/> –
    /// z. B. aus der Kategorie-Auswertung.
    /// <paramref name="categoryId"/> <c>null</c>: Buchungen ohne Kategorie.
    /// </summary>
    public void PrepareCategoryFilter(int? categoryId, DateOnly from, DateOnly to, int? accountId = null)
    {
        _suppressReload = true;
        _idFilter = null;
        IdFilterText = null;
        _pendingAccountId = accountId;
        SelectedAccount = LookupService.AllAccounts;
        SearchText = null;
        _pendingCategoryId = categoryId;
        OnlyUncategorized = categoryId is null;
        ClearTypeAndAmount();
        ChangedWithin = ChangedOptions[0];
        Period.Set(new DateRange(from, to));
        _suppressReload = false;
    }

    /// <summary>Suchtext im Zeitraum, aus allen Konten oder <paramref name="accountId"/> – z. B. <c>kosten:fix</c> aus der Auswertung.</summary>
    public void PrepareSearchFilter(string searchText, DateOnly from, DateOnly to, int? accountId = null)
    {
        _suppressReload = true;
        _idFilter = null;
        IdFilterText = null;
        _pendingAccountId = accountId;
        SelectedAccount = LookupService.AllAccounts;
        _pendingCategoryId = null;
        SelectedCategory = LookupService.AllCategories;
        OnlyUncategorized = false;
        SearchText = searchText;
        ClearTypeAndAmount();
        ChangedWithin = ChangedOptions[0];
        Period.Set(new DateRange(from, to));
        _suppressReload = false;
    }

    private sealed record FilterSnapshot(
        PeriodSnapshot? Period, string? SearchText, int? AccountId, int? CategoryId, bool OnlyUncategorized,
        TransactionType? Type, ChangedFilter Changed, string? MinAmountText, string? MaxAmountText,
        IReadOnlySet<int>? Ids, string? IdFilterText);

    public object Capture() => new FilterSnapshot(
        Period.Capture(), SearchText, SelectedAccount?.Id, SelectedCategory?.Id, OnlyUncategorized,
        SelectedType.Value, ChangedWithin.Value, MinAmountText, MaxAmountText, _idFilter, IdFilterText);

    /// <summary>Lädt nicht selbst neu; Konto und Kategorie wählt <see cref="LoadAsync"/> über die vorgemerkte Id wieder aus.</summary>
    public void Restore(object snapshot)
    {
        if (snapshot is not FilterSnapshot state)
        {
            return;
        }
        _suppressReload = true;
        _idFilter = state.Ids;
        IdFilterText = state.IdFilterText;
        _pendingAccountId = state.AccountId;
        SelectedAccount = LookupService.AllAccounts;
        _pendingCategoryId = state.CategoryId;
        SelectedCategory = LookupService.AllCategories;
        OnlyUncategorized = state.OnlyUncategorized;
        SearchText = state.SearchText;
        SelectedType = TypeOptions.FirstOrDefault(o => o.Value == state.Type) ?? TypeOptions[0];
        MinAmountText = state.MinAmountText;
        MaxAmountText = state.MaxAmountText;
        ChangedWithin = ChangedOptions.FirstOrDefault(o => o.Value == state.Changed) ?? ChangedOptions[0];
        if (state.Period is { } period)
        {
            Period.Restore(period);
        }
        _suppressReload = false;
    }

    private int? _pendingAccountId;

    /// <summary>Vorzuwählende Kategorie für die nächste Anzeige; erst nach dem Laden der Kategorien auswählbar.</summary>
    private int? _pendingCategoryId;

    protected override async Task LoadAsync()
    {
        _suppressReload = true;
        try
        {
            var accountId = _pendingAccountId ?? SelectedAccount?.Id;
            _pendingAccountId = null;
            var categoryId = _pendingCategoryId ?? SelectedCategory?.Id;
            _pendingCategoryId = null;

            Accounts.Clear();
            Accounts.Add(LookupService.AllAccounts);
            foreach (var account in await _lookup.GetAccountsInUseAsync(accountId))
            {
                Accounts.Add(account);
            }
            Categories.Clear();
            Categories.Add(LookupService.AllCategories);
            foreach (var category in await _lookup.GetCategoriesAsync())
            {
                Categories.Add(category);
            }

            SelectedAccount = Accounts.FirstOrDefault(a => a.Id == accountId) ?? LookupService.AllAccounts;
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == categoryId) ?? LookupService.AllCategories;
            Period.Refresh(await _reports.GetFirstBookingDateAsync());
            SearchSuggestions = await _searchCompletion.GetDataAsync(DateOnly.FromDateTime(DateTime.Today));
        }
        finally
        {
            _suppressReload = false;
        }
        await QueryAsync();
    }

    partial void OnSearchTextChanged(string? value) => DebounceReload();

    private void DebounceReload()
    {
        if (!_suppressReload)
        {
            _searchDebounce.Stop();
            _searchDebounce.Start();
        }
    }

    partial void OnMinAmountTextChanged(string? value) => DebounceReload();
    partial void OnMaxAmountTextChanged(string? value) => DebounceReload();
    partial void OnSelectedTypeChanged(Option<TransactionType?> value) => ReloadUnlessSuppressed();
    partial void OnSelectedAccountChanged(AccountOption? value) => ReloadUnlessSuppressed();
    partial void OnChangedWithinChanged(Option<ChangedFilter> value)
    {
        if (!_suppressReload)
        {
            ShowAllPeriodsForChanges(value.Value);
            _ = ReloadAsync();
        }
    }
    partial void OnSelectedCategoryChanged(CategoryOption? value) => ReloadUnlessSuppressed();
    partial void OnOnlyUncategorizedChanged(bool value) => ReloadUnlessSuppressed();

    [RelayCommand]
    private async Task NewTransactionAsync()
    {
        if (await _editors.NewTransactionAsync(SelectedAccount?.Id))
        {
            await ReloadAsync();
        }
    }

    /// <summary>Foto oder PDF eines Kassenbons wählen; danach die aufgeteilte bzw. vorgemerkte Buchung zeigen lassen.</summary>
    [RelayCommand]
    private async Task ScanReceiptAsync()
    {
        if (Dialogs.AskOpenFile("Kassenbon öffnen", Infrastructure.Receipts.ReceiptScanner.FileFilter) is not { } path
            || await _editors.ScanReceiptAsync(path) is not { Outcome: Infrastructure.Receipts.ReceiptScanOutcome.Saved } result)
        {
            return;
        }
        Dialogs.ShowSuccess(result.Message, result.TransactionId is { } id ? ShowAction([id], "Buchung zum Kassenbon") : null);
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task NewTransferAsync()
    {
        if (await _editors.NewTransferAsync(SelectedAccount?.Id))
        {
            await ReloadAsync();
        }
    }

    /// <summary>Nicht erkannte Umbuchungen über alle Konten und den gesamten Zeitraum suchen und bestätigen lassen.</summary>
    [RelayCommand]
    private async Task FindTransfersAsync()
    {
        if (await _editors.FindTransfersAsync(DateRange.All) is { } result)
        {
            Dialogs.ShowSuccess(result.Message, ShowAction(result.Ids, $"{result.Ids.Count / 2} verknüpfte Umbuchung(en) von {DateTime.Now:HH:mm} Uhr"));
            await ReloadAsync();
        }
    }

    [RelayCommand]
    private async Task EditAsync(TransactionListItem? item)
    {
        if (SelectedItems.Count > 1)
        {
            await EditSelectionAsync();
        }
        else if (item is not null && await _editors.EditTransactionAsync(item.Id))
        {
            await ReloadAsync();
        }
    }

    /// <summary>Kategorie, Tags und Notiz aller markierten Buchungen in einem Dialog.</summary>
    private async Task EditSelectionAsync()
    {
        var ids = SelectedItems.Select(i => i.Id).ToHashSet();
        if (await _editors.EditTransactionsAsync(ids) is not var (result, change))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await QueryAsync();
            RestoreSelection(ids);
        });
        ReportBulkEdit(result, change);
    }

    private void ReportBulkEdit(TransactionBulkResult result, TransactionBulkChange change)
    {
        if (result.ChangedIds.Count > 0)
        {
            var message = $"{result.ChangedIds.Count} Buchung(en) bearbeitet.";
            Dialogs.ShowSuccess(message, ShowAction(result.ChangedIds, $"{message} ({DateTime.Now:HH:mm} Uhr)"));
        }
        else if (result.CategorySkippedIds.Count == 0)
        {
            Dialogs.ShowInfo("Nichts geändert", "Die markierten Buchungen hatten die gewählten Werte bereits.");
        }
        if (change.Category is not null && result.CategorySkippedIds.Count > 0)
        {
            Dialogs.ShowWarning("Kategorie nicht bei allen geändert",
                $"{result.CategorySkippedIds.Count} Buchung(en) behielten ihre Kategorie: aufgeteilte Buchungen, Umbuchungen und Wertpapierbuchungen " +
                "haben keine einzelne Kategorie und lassen sich nur einzeln bearbeiten.",
                ShowAction(result.CategorySkippedIds, $"{result.CategorySkippedIds.Count} übersprungene Buchung(en) von {DateTime.Now:HH:mm} Uhr"));
        }
    }

    /// <summary>Hinweis für die Rückfrage: Ein verknüpfter Kassenbon wird mit gelöscht – ohne Buchung gibt es keinen Bon.</summary>
    private async Task<string> ReceiptNoteAsync(int transactionId) =>
        await _receipts.GetForTransactionAsync(transactionId) is { } receipt
            ? $"\n\nDer Kassenbon vom {receipt.PurchaseDate:dd.MM.yyyy} ({receipt.Merchant}, {receipt.ItemCount} Positionen) wird mit gelöscht."
            : "";

    /// <summary>Löschen bewusst nur einzeln – bei Mehrfachauswahl würde Entf sonst still nur eine der markierten Buchungen treffen.</summary>
    private bool CanDelete(TransactionListItem? item) => item is not null && SelectedItems.Count <= 1;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync(TransactionListItem? item)
    {
        if (item is null)
        {
            return;
        }
        if (await _depotTransactions.FindLinkedByCashTransactionAsync(item.Id) is { } depotTransaction)
        {
            await DeleteWithDepotTransactionAsync(item, depotTransaction);
            return;
        }
        var what = item.Kind == TransactionKind.Transfer ? "Umbuchung (beide Seiten)" : "Buchung";
        if (!await Dialogs.ConfirmAsync($"{what} löschen",
                $"{item.BookingDate:dd.MM.yyyy} · {item.Counterparty} · {MoneyFormat.Format(item.Amount)}{await ReceiptNoteAsync(item.Id)}\n\nWirklich löschen?",
                "_Löschen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await _transactions.DeleteAsync(item.Id);
            await QueryAsync();
        });
    }

    /// <summary>Buchungen von Depot-Transaktionen gibt es nur zusammen mit diesen – nach Rückfrage wird beides gelöscht.</summary>
    private async Task DeleteWithDepotTransactionAsync(TransactionListItem item, LinkedDepotTransaction depotTransaction)
    {
        var what = $"{DisplayNames.Of(depotTransaction.Type)}{(depotTransaction.SecurityName is { } name ? $" {name}" : "")}";
        if (!await Dialogs.ConfirmAsync("Depot-Transaktion löschen",
                $"{item.BookingDate:dd.MM.yyyy} · {MoneyFormat.Format(item.Amount)}\n\nDiese Buchung gehört zu „{what}“ vom {depotTransaction.Date:dd.MM.yyyy} "
                + $"im {depotTransaction.DepotName}. Die Depot-Transaktion wird samt dieser Buchung gelöscht.",
                "_Beides löschen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await _depotTransactions.DeleteAsync(depotTransaction.Id);
            await QueryAsync();
        });
    }

    private bool CanAssignCategory() => SelectedItems.Count > 0;

    [RelayCommand(CanExecute = nameof(CanAssignCategory))]
    private async Task AssignCategoryAsync()
    {
        var ids = SelectedItems.Select(i => i.Id).ToHashSet();
        if (await _editors.AssignCategoryAsync(ids) is not var (result, category))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await QueryAsync();
            RestoreSelection(ids);
        });
        ReportAssignment(result, category);
    }

    private void ReportAssignment(CategoryAssignmentResult result, CategoryOption category)
    {
        if (result.AssignedIds.Count > 0)
        {
            var count = result.AssignedIds.Count;
            var message = category.Id is null ? $"Bei {count} Buchung(en) wurde die Kategorie entfernt." : $"{count} Buchung(en) → „{category.Path}“ zugeordnet.";
            Dialogs.ShowSuccess(message, ShowAction(result.AssignedIds, $"{message} ({DateTime.Now:HH:mm} Uhr)"));
        }
        if (result.SkippedIds.Count > 0)
        {
            Dialogs.ShowWarning("Nicht alle Buchungen geändert",
                $"{result.SkippedIds.Count} Buchung(en) wurden übersprungen: aufgeteilte Buchungen, Umbuchungen und Wertpapierbuchungen " +
                "haben keine einzelne Kategorie und lassen sich nur einzeln bearbeiten.",
                ShowAction(result.SkippedIds, $"{result.SkippedIds.Count} übersprungene Buchung(en) von {DateTime.Now:HH:mm} Uhr"));
        }
    }

    [RelayCommand]
    private void ClearSelection() => SelectedItems.Clear();

    [RelayCommand]
    private async Task CreateRuleAsync(TransactionListItem? item)
    {
        if (item is null)
        {
            return;
        }
        var details = await _transactions.GetAsync(item.Id);
        var template = new RuleTemplate(item.Counterparty, details?.Transaction.SingleCategoryId, item.Counterparty);
        if (await _editors.EditRuleAsync(null, template) is not { AppliedIds: var appliedIds })
        {
            return;
        }
        await ReloadAsync();
        Dialogs.ShowSuccess(RuleMessages.Saved(appliedIds.Count),
            appliedIds.Count == 0 ? null : ShowAction(appliedIds, RuleMessages.HistoryText(appliedIds.Count)));
    }

    /// <summary>Öffnet die gespeicherte Website des Empfängers, sonst eine Internetsuche nach ihm.</summary>
    [RelayCommand]
    private async Task OpenWebsiteAsync(TransactionListItem? item)
    {
        if (item is null)
        {
            return;
        }
        await RunAsync(async () =>
        {
            var url = await _counterpartyLinks.GetUrlAsync(item.Counterparty) ?? CounterpartyWeb.SearchUrl(item.Counterparty, item.Purpose);
            if (url is null)
            {
                Dialogs.ShowInfo("Keine Suche möglich", "Die Buchung hat weder Empfänger noch Verwendungszweck.");
                return;
            }
            Browser.Open(url);
        });
    }

    [RelayCommand]
    private async Task EditWebsiteAsync(TransactionListItem? item)
    {
        if (item is null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(item.Counterparty))
        {
            Dialogs.ShowInfo("Kein Empfänger", "Die Buchung hat keinen Empfänger, dem eine Website zugeordnet werden könnte.");
            return;
        }
        if (await _editors.EditCounterpartyLinkAsync(item.Counterparty))
        {
            Dialogs.ShowSuccess("Website des Empfängers gespeichert.");
        }
    }

    [RelayCommand]
    private async Task ApplyRulesAsync()
    {
        await RunAsync(async () =>
        {
            var ids = await _transactions.ApplyRulesToUncategorizedAsync();
            if (ids.Count == 0)
            {
                Dialogs.ShowSuccess("Keine weiteren Buchungen zugeordnet.");
            }
            else
            {
                Dialogs.ShowSuccess($"{ids.Count} Buchung(en) automatisch kategorisiert.",
                    ShowAction(ids, $"{ids.Count} per Regel kategorisierte Buchung(en) von {DateTime.Now:HH:mm} Uhr"));
            }
            await QueryAsync();
        });
    }

    [RelayCommand]
    private void ResetFilters()
    {
        _suppressReload = true;
        _idFilter = null;
        IdFilterText = null;
        SearchText = null;
        SelectedAccount = LookupService.AllAccounts;
        SelectedCategory = LookupService.AllCategories;
        OnlyUncategorized = false;
        ClearTypeAndAmount();
        ChangedWithin = ChangedOptions[0];
        Period.Reset();
        _suppressReload = false;
        _ = ReloadAsync();
    }

    private void ClearTypeAndAmount()
    {
        SelectedType = TypeOptions[0];
        MinAmountText = null;
        MaxAmountText = null;
    }

    private static decimal? ParseAmount(string? text) =>
        AmountParser.TryParse(text ?? "", out var amount) ? Math.Abs(amount) : null;

    private void ReloadUnlessSuppressed()
    {
        if (!_suppressReload)
        {
            _ = ReloadAsync();
        }
    }

    private Task ReloadAsync() => RunAsync(QueryAsync);

    private async Task QueryAsync()
    {
        if (Period.Range is not { } range || !IsSearchTextValid())
        {
            return;
        }
        var filter = new TransactionFilter
        {
            AccountId = SelectedAccount?.Id,
            Range = _idFilter is null ? range : DateRange.All,
            SearchText = SearchText,
            CategoryId = SelectedCategory?.Id,
            OnlyUncategorized = OnlyUncategorized,
            Ids = _idFilter,
            ChangedSince = ResolveChangedSince(),
            Type = SelectedType.Value,
            MinAmount = ParseAmount(MinAmountText),
            MaxAmount = ParseAmount(MaxAmountText),
        };
        var result = await _transactions.QueryAsync(filter);

        Items.Clear();
        foreach (var item in result.Items)
        {
            Items.Add(item);
        }
        Summary = result.Summary;
        Count = result.Items.Count;
        HasDamagedText = result.Items.Any(i => $"{i.Counterparty}{i.Purpose}{i.Notes}".Contains(Domain.Importing.UmlautRepair.Damaged));
        ShowRunningBalance = filter.AccountId is not null;
    }

    private bool IsSearchTextValid()
    {
        try
        {
            SearchQuery.Parse(SearchText);
            SearchError = null;
            return true;
        }
        catch (SearchQueryException e)
        {
            SearchError = e.Message;
            return false;
        }
    }

    /// <summary>
    /// Zeigt genau diese Buchungen (aus allen Konten und Zeiträumen), z. B. die einer Meldung. Für die Anzeige auf einer anderen
    /// Seite vor der Navigation aufrufen; auf dieser Seite danach neu laden.
    /// </summary>
    public void PrepareIdFilter(IReadOnlyCollection<int> ids, string description)
    {
        _suppressReload = true;
        _idFilter = ids.ToHashSet();
        IdFilterText = description;
        _pendingAccountId = null;
        SelectedAccount = LookupService.AllAccounts;
        SelectedCategory = LookupService.AllCategories;
        OnlyUncategorized = false;
        SearchText = null;
        ClearTypeAndAmount();
        ChangedWithin = ChangedOptions[0];
        Period.Set(new AllShortcut());
        _suppressReload = false;
    }

    /// <summary>Von jeder Seite aus: genau diese Buchungen auf der Buchungsseite zeigen.</summary>
    public async Task ShowIdsAsync(IReadOnlyCollection<int> ids, string description)
    {
        PrepareIdFilter(ids, description);
        _navigation.Navigate(typeof(TransactionsPage));
        await ReloadAsync();
    }

    /// <summary>„Anzeigen“ für eine Meldung über diese Buchungen – funktioniert auch später aus dem Meldungsverlauf.</summary>
    public MessageAction ShowAction(IReadOnlyCollection<int> ids, string description) =>
        new("Anzeigen", () => ShowIdsAsync(ids, description));

    [RelayCommand]
    private Task ClearIdFilterAsync()
    {
        _idFilter = null;
        IdFilterText = null;
        return ReloadAsync();
    }

    /// <summary>
    /// Wer nach zuletzt geänderten Buchungen sucht, meint selten nur die des aktuellen Zeitraums – daher sichtbar auf
    /// „Alles“ stellen statt den Zeitraum still zu übergehen.
    /// </summary>
    private void ShowAllPeriodsForChanges(ChangedFilter changed)
    {
        if (changed != ChangedFilter.Any)
        {
            Period.Set(new AllShortcut());
        }
    }

    private DateTime? ResolveChangedSince() => ChangedWithin.Value switch
    {
        ChangedFilter.Today => DateTime.Today,
        ChangedFilter.Last7Days => DateTime.Today.AddDays(-6),
        _ => null,
    };
}
