using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Beträge werden ohne Vorzeichen eingegeben; die Richtung kommt aus dem Schalter Ausgabe/Einnahme.
/// In der Aufteilung bedeutet ein negativer Betrag die Gegenrichtung (z. B. Pfand beim Einkauf).
/// </summary>
public sealed partial class TransactionEditorViewModel(
    TransactionService transactions, LookupService lookup, CategorySuggestionService suggestions, EditorLauncher editors,
    ReceiptService receipts) : EditorViewModel
{
    private int? _id;
    private CategorySuggestion? _suggestion;
    private CancellationTokenSource? _suggestionDelay;
    private Task<CategorySuggester>? _suggester;
    private bool _ready;

    /// <summary>Pause nach der letzten Eingabe, bevor der Vorschlag neu ermittelt wird.</summary>
    private static readonly TimeSpan SuggestionDelay = TimeSpan.FromMilliseconds(300);

    public override string Title => _id is null ? "Neue Buchung" : "Buchung bearbeiten";
    public override double DialogWidth => 620;

    public ObservableCollection<AccountOption> Accounts { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<string> TagSuggestions { get; } = [];
    public ObservableCollection<SplitLineViewModel> SplitLines { get; } = [];

    public bool IsNew => _id is null;

    /// <summary>Verknüpfter Kassenbon: Betrag und Aufteilung kommen aus dem Bon und werden dort geändert.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReceipt), nameof(ReceiptText), nameof(CanEditAmountAndSplits))]
    public partial ReceiptSummary? Receipt { get; set; }

    public bool HasReceipt => Receipt is not null;

    public bool CanEditAmountAndSplits => !HasReceipt;

    public string? ReceiptText => Receipt is { } r
        ? $"Kassenbon {r.Merchant} vom {r.PurchaseDate:dd.MM.yyyy} · {r.ItemCount} Position(en) · {MoneyFormat.Format(r.Total)}"
        : null;

    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    [ObservableProperty]
    public partial bool IsExpense { get; set; } = true;

    [ObservableProperty]
    public partial DateTime? BookingDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? ValueDate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemainingAmount), nameof(IsSplitBalanced))]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string Counterparty { get; set; } = "";

    [ObservableProperty]
    public partial string? CounterpartyIban { get; set; }

    [ObservableProperty]
    public partial string Purpose { get; set; } = "";

    [ObservableProperty]
    public partial string? BookingText { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    [ObservableProperty]
    public partial string TagsText { get; set; } = "";

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    public partial bool IsSplit { get; set; }

    [ObservableProperty]
    public partial bool ApplyRules { get; set; } = true;

    /// <summary>Von der Bank noch nicht gebucht; der nächste Import bucht sie mit den Bankdaten.</summary>
    [ObservableProperty]
    public partial bool IsPending { get; set; }

    /// <summary>Importierte Buchungen kommen von der Bank und können nicht vorgemerkt sein.</summary>
    [ObservableProperty]
    public partial bool CanChangePending { get; set; } = true;

    /// <summary>Hinweis „Vorschlag: … (7 von 8 Buchungen …)“ mit Schaltflächen; leer, wenn es keinen Vorschlag (mehr) gibt.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    public partial string? SuggestionText { get; set; }

    public bool HasSuggestion => SuggestionText is not null && !IsSplit;

    public decimal RemainingAmount => (AmountParser.ParseOrNull(AmountText) ?? 0) - SplitLines.Sum(l => l.Amount ?? 0);
    public bool IsSplitBalanced => RemainingAmount == 0;

    public async Task InitializeAsync(int? transactionId, int? defaultAccountId)
    {
        _id = transactionId;
        var details = transactionId is { } id ? await transactions.GetAsync(id) : null;
        foreach (var account in await lookup.GetAccountsInUseAsync(details?.Transaction.AccountId))
        {
            Accounts.Add(account);
        }
        await ReloadCategoriesAsync();
        foreach (var tag in await transactions.GetTagNamesAsync())
        {
            TagSuggestions.Add(tag);
        }

        SelectedAccount = Accounts.FirstOrDefault(a => a.Id == defaultAccountId) ?? Accounts.FirstOrDefault();
        SelectedCategory = LookupService.NoCategory;

        if (details is not null)
        {
            await EnsureCategoriesKnownAsync(details.Transaction);
            LoadFrom(details.Transaction);
            Receipt = await receipts.GetForTransactionAsync(details.Transaction.Id);
            await ShowReceiptArticlesAsync(details.Transaction.Id);
            await LoadSuggestionAsync(details.Transaction.Id);
        }
        _ready = true;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(IsNew));
    }

    private async Task LoadSuggestionAsync(int transactionId)
    {
        ShowSuggestion(await suggestions.SuggestForTransactionAsync(transactionId));
    }

    private void ShowSuggestion(CategorySuggestion? suggestion)
    {
        var category = Categories.FirstOrDefault(c => c.Id == suggestion?.CategoryId);
        if (suggestion is null || category is null)
        {
            ClearSuggestion();
            return;
        }
        _suggestion = suggestion;
        SuggestionText = SuggestionTexts.Notice(suggestion, category.Path);
    }

    private void ClearSuggestion()
    {
        _suggestion = null;
        SuggestionText = null;
    }

    private bool SuggestionApplies => _ready && !IsSplit && SelectedCategory?.Id is null;

    partial void OnCounterpartyChanged(string value) => ScheduleSuggestion();
    partial void OnCounterpartyIbanChanged(string? value) => ScheduleSuggestion();
    partial void OnAmountTextChanged(string value) => ScheduleSuggestion();
    partial void OnIsExpenseChanged(bool value) => ScheduleSuggestion();
    partial void OnSelectedCategoryChanged(CategoryOption? value) => ScheduleSuggestion();

    /// <summary>
    /// Entprellt: jede Eingabe verwirft die laufende Wartezeit, nur die letzte löst die Ermittlung aus. Hat die Buchung schon
    /// eine Kategorie (oder ist sie aufgeteilt), verschwindet der Hinweis sofort.
    /// </summary>
    private void ScheduleSuggestion()
    {
        _suggestionDelay?.Cancel();
        if (!SuggestionApplies)
        {
            ClearSuggestion();
            return;
        }
        var delay = _suggestionDelay = new CancellationTokenSource();
        _ = UpdateSuggestionAfterDelayAsync(delay.Token);
    }

    private async Task UpdateSuggestionAfterDelayAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(SuggestionDelay, ct);
            await UpdateSuggestionAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Eine neuere Eingabe ist maßgeblich.
        }
    }

    /// <summary>Ermittelt den Vorschlag aus den aktuellen Eingaben (ohne Wartezeit); die Lernbasis wird nur einmal je Dialog geladen.</summary>
    internal async Task UpdateSuggestionAsync(CancellationToken ct = default)
    {
        CategorySuggestion? found = null;
        if (SuggestionApplies && TryBuildFacts(out var facts))
        {
            try
            {
                found = (await (_suggester ??= suggestions.CreateSuggesterAsync())).Suggest(facts);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Der Vorschlag ist nur ein Hinweis; ein Fehler beim Laden der Lernbasis soll das Erfassen nicht stören.
                _suggester = null;
            }
        }
        ct.ThrowIfCancellationRequested();
        if (SuggestionApplies)
        {
            ShowSuggestion(found);
        }
    }

    private bool TryBuildFacts(out BookingFacts facts)
    {
        var amount = SignedAmount();
        facts = null!;
        if (amount == 0 || (string.IsNullOrWhiteSpace(Counterparty) && string.IsNullOrWhiteSpace(CounterpartyIban)))
        {
            return false;
        }
        facts = new BookingFacts(BookingDate.ToDateOnly() ?? DateOnly.FromDateTime(DateTime.Today), amount, Counterparty.Trim(),
            string.IsNullOrWhiteSpace(CounterpartyIban) ? null : CounterpartyIban.Trim(), Purpose, BookingText);
        return true;
    }

    /// <summary>Betrag mit Vorzeichen aus Eingabe und Schalter Ausgabe/Einnahme; 0, wenn noch kein gültiger Betrag dasteht.</summary>
    private decimal SignedAmount() => (IsExpense ? -1 : 1) * Math.Abs(AmountParser.ParseOrNull(AmountText) ?? 0);

    [RelayCommand]
    private void AcceptSuggestion()
    {
        if (_suggestion is null)
        {
            return;
        }
        // Setzt nur die Auswahl im Dialog; gespeichert wird erst mit „Speichern“.
        SelectedCategory = FindCategory(_suggestion.CategoryId);
        ClearSuggestion();
    }

    [RelayCommand]
    private async Task CreateRuleFromSuggestionAsync()
    {
        if (_suggestion is null)
        {
            return;
        }
        var suggested = _suggestion;
        var template = SuggestionTexts.RuleTemplateFor(suggested, Counterparty, CounterpartyIban, SignedAmount());
        if (await editors.EditRuleAsync(null, template) is not { } result)
        {
            return;
        }
        var appliedIds = result.AppliedIds;

        if (_id is not { } id)
        {
            // Neue Buchung: es gibt noch nichts in der Datenbank, das die Regel zuordnen könnte. Der Dialog übernimmt die
            // Kategorie der gespeicherten Regel (ggf. im Regel-Dialog geändert); „Speichern“ lässt die Regeln dann in
            // Ruhe, weil die Buchung nicht mehr unkategorisiert ist.
            SelectedCategory = FindCategory(result.CategoryId);
            return;
        }

        // Die Regel hat diese Buchung ggf. schon in der Datenbank kategorisiert – der Dialog zeigt dann dieselbe Kategorie,
        // sonst würde „Speichern“ sie wieder entfernen.
        if (appliedIds.Contains(id) && await transactions.GetAsync(id) is { } details)
        {
            SelectedCategory = FindCategory(details.Transaction.SingleCategoryId);
        }
        ClearSuggestion();
    }

    partial void OnIsSplitChanged(bool value)
    {
        if (value && SplitLines.Count == 0)
        {
            AddLine(AmountText, SelectedCategory);
            AddLine("", LookupService.NoCategory);
        }
        else if (!value && SplitLines.Count > 0)
        {
            SelectedCategory = SplitLines[0].SelectedCategory ?? LookupService.NoCategory;
            SplitLines.Clear();
        }
        NotifySplitChanged();
        ScheduleSuggestion();
    }

    [RelayCommand]
    private void AddSplitLine() => AddLine(RemainingAmount > 0 ? AmountParser.Format(RemainingAmount) : "", LookupService.NoCategory);

    [RelayCommand]
    private void RemoveSplitLine(SplitLineViewModel line)
    {
        SplitLines.Remove(line);
        NotifySplitChanged();
    }

    [RelayCommand]
    private void AddTag(string tag) => TagsText = TagText.Append(TagsText, tag);

    protected override async Task SaveCoreAsync()
    {
        var account = SelectedAccount?.Id ?? throw new DomainException("Bitte ein Konto auswählen.");
        var date = BookingDate.ToDateOnly() ?? throw new DomainException("Bitte ein Buchungsdatum angeben.");
        if (!AmountParser.TryParse(AmountText, out var entered))
        {
            throw new DomainException("Bitte einen gültigen Betrag eingeben.");
        }

        var sign = IsExpense ? -1 : 1;
        var amount = sign * Math.Abs(entered);
        var splits = IsSplit ? BuildSplitLines(sign) : [new SplitLine(amount, SelectedCategory?.Id)];

        SavedTransactionId = await transactions.SaveAsync(new TransactionDraft(
            _id, account, date, ValueDate.ToDateOnly(), amount, Counterparty, CounterpartyIban, Purpose,
            BookingText, Notes, splits, TagText.Parse(TagsText), ApplyRules && IsNew, IsPending));
    }

    /// <summary>Id der Buchung nach dem Speichern.</summary>
    public int? SavedTransactionId { get; private set; }

    private List<SplitLine> BuildSplitLines(int sign)
    {
        if (SplitLines.Any(l => l.Amount is null))
        {
            throw new DomainException("Bitte in jeder Zeile der Aufteilung einen Betrag eingeben.");
        }
        if (!IsSplitBalanced)
        {
            throw new DomainException($"Es sind noch {MoneyFormat.Format(RemainingAmount)} nicht verteilt.");
        }
        return SplitLines.Select(l => new SplitLine(sign * l.Amount!.Value, l.SelectedCategory?.Id, l.Note)).ToList();
    }

    private void LoadFrom(Transaction t)
    {
        var sign = t.Amount < 0 ? -1 : 1;
        IsExpense = sign < 0;
        SelectedAccount = Accounts.FirstOrDefault(a => a.Id == t.AccountId) ?? SelectedAccount;
        BookingDate = t.BookingDate.ToDateTime();
        ValueDate = t.ValueDate.ToDateTime();
        AmountText = AmountParser.Format(Math.Abs(t.Amount));
        Counterparty = t.Counterparty;
        CounterpartyIban = t.CounterpartyIban;
        Purpose = t.Purpose;
        BookingText = t.BookingText;
        Notes = t.Notes;
        TagsText = string.Join(", ", t.Tags.Select(tag => tag.Name));
        IsPending = t.IsPending;
        CanChangePending = t.ImportHash is null;
        LoadSplits(t);
    }

    private void LoadSplits(Transaction t)
    {
        var sign = t.Amount < 0 ? -1 : 1;
        if (t.IsSplit)
        {
            foreach (var split in t.Splits.OrderBy(s => s.Id))
            {
                AddLine(AmountParser.Format(sign * split.Amount), FindCategory(split.CategoryId), split.Note);
            }
            IsSplit = true;
        }
        else
        {
            SelectedCategory = FindCategory(t.SingleCategoryId);
        }
    }

    /// <summary>Bon öffnen und ändern; danach kommt die neu berechnete Aufteilung aus der Datenbank.</summary>
    [RelayCommand]
    private async Task ShowReceiptAsync()
    {
        if (Receipt is not { } receipt || _id is not { } id || !await editors.EditReceiptAsync(receipt.ReceiptId))
        {
            return;
        }
        await ReloadAfterReceiptChangeAsync(id);
    }

    /// <summary>Bon und Aufteilung neu aus der Datenbank – der Bon-Dialog hat beides gerade geändert.</summary>
    internal async Task ReloadAfterReceiptChangeAsync(int id)
    {
        Receipt = await receipts.GetForTransactionAsync(id);
        if ((await transactions.GetAsync(id))?.Transaction is not { } updated)
        {
            // Der Bon hängt jetzt an einer anderen Buchung, und diese Vormerkung wurde dabei gelöscht.
            RequestClose(true);
            return;
        }
        // Im Bon-Dialog können neue Kategorien entstanden sein – ohne Neuladen stünden ihre Zeilen auf „Keine Kategorie“.
        await ReloadCategoriesAsync();
        IsSplit = false;
        SplitLines.Clear();
        LoadSplits(updated);
        await ShowReceiptArticlesAsync(id);
        NotifySplitChanged();
    }

    /// <summary>
    /// Bei einer Buchung mit Bon steht an jeder Zeile der Artikel ihrer Bon-Position. Auch eine Buchung mit nur einer Position
    /// erscheint dafür als Aufteilung – zu ändern ist ohnehin nichts, Betrag und Aufteilung kommen aus dem Bon.
    /// </summary>
    private async Task ShowReceiptArticlesAsync(int transactionId)
    {
        if (Receipt is null || await receipts.GetSplitArticlesAsync(transactionId) is not { } articles)
        {
            return;
        }
        if (!IsSplit && articles.Count == 1)
        {
            SplitLines.Add(new SplitLineViewModel(NotifySplitChanged) { AmountText = AmountText, SelectedCategory = SelectedCategory });
            IsSplit = true;
        }
        if (articles.Count != SplitLines.Count)
        {
            return;
        }
        for (var i = 0; i < articles.Count; i++)
        {
            var line = SplitLines[i];
            line.ArticleName = articles[i]?.Name ?? line.Note ?? ReceiptSplitBuilder.DeviationNote;
            line.IsDiscount = articles[i]?.IsDiscount ?? false;
        }
    }

    private async Task ReloadCategoriesAsync()
    {
        Categories.ReplaceWith([LookupService.NoCategory, .. await lookup.GetCategoriesAsync()]);
    }

    /// <summary>Kennt die Liste eine Kategorie der Buchung nicht (z. B. eben in einem anderen Dialog angelegt), wird sie neu geladen.</summary>
    private async Task EnsureCategoriesKnownAsync(Transaction t)
    {
        if (t.Splits.Any(s => s.CategoryId is { } id && Categories.All(c => c.Id != id)))
        {
            await ReloadCategoriesAsync();
        }
    }

    /// <summary>
    /// Fehlt eine Kategorie auch nach dem Neuladen, bleibt ihre Id erhalten: Speichern darf die Zuordnung nicht still löschen.
    /// </summary>
    private CategoryOption FindCategory(int? id) => id is null
        ? LookupService.NoCategory
        : Categories.FirstOrDefault(c => c.Id == id) ?? new CategoryOption(id, UnknownCategoryName, UnknownCategoryName, 0, null, null);

    internal const string UnknownCategoryName = "Unbekannte Kategorie";

    private void AddLine(string amount, CategoryOption? category, string? note = null)
    {
        SplitLines.Add(new SplitLineViewModel(NotifySplitChanged) { AmountText = amount, SelectedCategory = category, Note = note });
        NotifySplitChanged();
    }

    private void NotifySplitChanged()
    {
        OnPropertyChanged(nameof(RemainingAmount));
        OnPropertyChanged(nameof(IsSplitBalanced));
    }
}
