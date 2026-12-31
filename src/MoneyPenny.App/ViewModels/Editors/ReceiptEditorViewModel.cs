using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.Infrastructure.Receipts;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Passende Buchung zur Auswahl im Bon-Dialog.</summary>
public sealed record ReceiptCandidateOption(ReceiptTransactionCandidate Candidate)
{
    public string Label =>
        $"{Candidate.BookingDate:dd.MM.yyyy} · {Candidate.AccountName} · {Candidate.Counterparty} · {MoneyFormat.Format(Candidate.Amount, signed: true)}"
        + (Candidate.IsPending ? " · vorgemerkt" : "")
        + (Candidate.IsEarlier ? " · vor dem Kaufdatum" : "");
}

/// <summary>
/// Kassenbon prüfen und übernehmen: links das Bild, rechts Kopf, Positionen mit Artikel und Kategorie, Summenkontrolle und
/// Ziel (Buchung aufteilen, Vormerkung anlegen, nur ablegen). Der Bon wird gelesen, während der Dialog schon offen ist.
/// </summary>
public sealed partial class ReceiptEditorViewModel(ReceiptService receipts, ReceiptProfileService receiptProfiles, EditorLauncher editors,
    LookupService lookup, ReceiptPreviewRenderer preview, DialogService dialogs, ILogger<ReceiptEditorViewModel> log) : EditorViewModel
{
    private const string GenericLayout = "Allgemein";

    private byte[] _content = [];
    private string _fileName = "";

    /// <summary>Händlerformat, mit dem der Bon gelesen wurde.</summary>
    private string _layout = GenericLayout;

    /// <summary>Gesetzt beim Bearbeiten eines gespeicherten Bons; dann lässt sich nur die verknüpfte Buchung wechseln.</summary>
    private int? _receiptId;

    /// <summary>Solange ein Bon angezeigt wird, lösen Datum und Summe noch keine neue Suche nach Buchungen aus.</summary>
    private bool _showing;

    /// <summary>Zählt die Suchen mit; eine überholte Antwort wird verworfen.</summary>
    private int _candidateSearch;

    public override string Title => IsEditMode ? "Kassenbon bearbeiten" : "Kassenbon";
    public override string SaveButtonText => IsEditMode ? "_Speichern" : "Ü_bernehmen";

    public bool IsEditMode => _receiptId is not null;

    /// <summary>Aus dem Bon-Ordner: Nebenaktion „Kein Kassenbon – ignorieren“, damit die Datei nicht wieder angeboten wird.</summary>
    public bool AllowIgnore { get; set; }

    public bool IsIgnored { get; private set; }

    public override string? SecondaryButtonText => AllowIgnore && !IsEditMode ? "Kein Kassenbon – _ignorieren" : null;
    /// <summary>Vormerkung und „nur ablegen“ gibt es nur beim Übernehmen; ein gespeicherter Bon kann die Buchung wechseln.</summary>
    public bool IsNewReceipt => !IsEditMode;
    public override double DialogWidth => 1300;

    public ObservableCollection<ReceiptItemRowViewModel> Items { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<AccountOption> Accounts { get; } = [];
    public ObservableCollection<ReceiptCandidateOption> Candidates { get; } = [];

    [ObservableProperty]
    public partial ImageSource? Image { get; set; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditFormat))]
    public partial bool IsReading { get; set; } = true;

    /// <summary>Nur beim Einlesen einer Datei – ein gespeicherter Bon wird nicht neu gelesen.</summary>
    public bool CanEditFormat => !IsEditMode && !IsReading;

    public string FormatButtonText => _layout == GenericLayout ? "_Format anlegen …" : "_Format anpassen …";

    [ObservableProperty]
    public partial string Merchant { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? PurchaseDate { get; set; }

    [ObservableProperty]
    public partial string TotalText { get; set; } = "";

    [ObservableProperty]
    public partial string? SourceText { get; set; }

    [ObservableProperty]
    public partial string? WarningsText { get; set; }

    [ObservableProperty]
    public partial string SumText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsSumBalanced { get; set; }

    [ObservableProperty]
    public partial bool LinkToTransaction { get; set; }

    [ObservableProperty]
    public partial bool CreatePending { get; set; }

    /// <summary>Gespeicherter Bon: die Verknüpfung bleibt, wie sie ist.</summary>
    [ObservableProperty]
    public partial bool KeepLink { get; set; }

    /// <summary>Gespeicherter Bon ohne Buchung (aus einer älteren Version): Er muss beim Speichern eine bekommen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKeepLink))]
    public partial bool IsUnlinked { get; set; }

    /// <summary>„Verknüpfung beibehalten“ gibt es nur für einen gespeicherten Bon mit Buchung.</summary>
    public bool CanKeepLink => IsEditMode && !IsUnlinked;

    /// <summary>Warnung, wenn derselbe Betrag beim selben Händler schon vor dem Kaufdatum gebucht wurde.</summary>
    [ObservableProperty]
    public partial string? EarlierBookingHint { get; set; }

    [ObservableProperty]
    public partial ReceiptCandidateOption? SelectedCandidate { get; set; }

    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    public bool HasCandidates => Candidates.Count > 0;

    public ReceiptSaveResult? Result { get; private set; }

    /// <summary>Der gespeicherte Bon hängt jetzt an einer anderen Buchung.</summary>
    public bool Relinked { get; private set; }
    public string? ResultMessage { get; private set; }

    public async Task InitializeAsync(string fileName, byte[] content)
    {
        _fileName = fileName;
        _content = content;
        await LoadLookupsAsync();
        _ = LoadAsync();
    }

    /// <summary>Gespeicherten Bon öffnen: Positionen mit ihren Artikeln, Bild aus der Datenbank; die Verknüpfung bleibt.</summary>
    public async Task InitializeForEditAsync(int receiptId)
    {
        _receiptId = receiptId;
        _fileName = $"Bon {receiptId}";
        OnPropertyChanged(nameof(Title));
        await LoadLookupsAsync();
        _ = LoadStoredAsync(receiptId);
    }

    private async Task LoadLookupsAsync()
    {
        IsBusy = true;
        Categories.ReplaceWith((await lookup.GetCategoriesAsync()).Prepend(LookupService.NoCategory));
        Accounts.ReplaceWith(await lookup.GetAccountsAsync());
        SelectedAccount = Accounts.FirstOrDefault(a => a.Type == AccountType.Checking) ?? Accounts.FirstOrDefault();
    }

    private async Task LoadStoredAsync(int receiptId)
    {
        try
        {
            var data = await receipts.LoadAsync(receiptId);
            if (data.Image is { } image)
            {
                _content = image.Data;
                Image = await LoadImageAsync();
            }
            Show(data.Proposal);
            SourceText = data.TransactionId is null ? "Gespeicherter Bon ohne Buchung" : "Gespeicherter Bon – die verknüpfte Buchung wird mit aufgeteilt";
            IsUnlinked = data.TransactionId is null;
            KeepLink = !IsUnlinked;
            IsReading = false;
            await SearchCandidatesAsync();
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
        }
        finally
        {
            IsReading = false;
            IsBusy = false;
        }
    }

    partial void OnTotalTextChanged(string value)
    {
        UpdateSum();
        _ = SearchCandidatesAsync();
    }

    partial void OnPurchaseDateChanged(DateTime? value) => _ = SearchCandidatesAsync();

    /// <summary>
    /// Neue Suche nach passenden Buchungen, nachdem Kaufdatum oder Summe geändert wurden – sonst bliebe bei einem falsch erkannten
    /// Datum nur die Vormerkung, und der Einkauf zählte doppelt.
    /// </summary>
    private async Task SearchCandidatesAsync()
    {
        if (_showing || IsReading)
        {
            return;
        }
        var search = ++_candidateSearch;
        var total = AmountParser.ParseOrNull(TotalText);
        var date = PurchaseDate.ToDateOnly();
        try
        {
            var found = total is { } t && date is { } d ? await receipts.FindCandidatesAsync(Merchant, t, d) : [];
            if (search == _candidateSearch)
            {
                ShowCandidates(found);
            }
        }
        catch (Exception e)
        {
            // Läuft im Hintergrund der Eingabe: Ein Fehler darf den Dialog nicht beenden, die Auswahl bleibt dann die alte.
            log.LogWarning(e, "Kassenbon {File}: Suche nach passenden Buchungen fehlgeschlagen", _fileName);
        }
    }

    /// <summary>
    /// Vorauswahl beim Übernehmen: eine Buchung aus dem üblichen Zeitraum, sonst eine Vormerkung. Ältere Buchungen beim selben
    /// Händler werden nie vorausgewählt, aber angeboten und angemahnt. Beim gespeicherten Bon bleibt die Wahl des Nutzers.
    /// </summary>
    private void ShowCandidates(IReadOnlyList<ReceiptTransactionCandidate> found)
    {
        var previous = SelectedCandidate?.Candidate.TransactionId;
        Candidates.ReplaceWith(found.Select(c => new ReceiptCandidateOption(c)));
        OnPropertyChanged(nameof(HasCandidates));
        var near = Candidates.Where(c => !c.Candidate.IsEarlier).ToList();
        SelectedCandidate = Candidates.FirstOrDefault(c => c.Candidate.TransactionId == previous) ?? near.FirstOrDefault() ?? Candidates.FirstOrDefault();
        EarlierBookingHint = found.FirstOrDefault(c => c.IsEarlier) is { } earlier
            ? $"Achtung: Am {earlier.BookingDate:dd.MM.yyyy} wurden bei „{earlier.Counterparty}“ schon {MoneyFormat.Format(-earlier.Amount)} gebucht – "
              + "vermutlich dieser Einkauf. Kaufdatum prüfen und oben diese Buchung wählen, sonst zählt er doppelt."
            : null;

        if (IsEditMode)
        {
            if (IsUnlinked)
            {
                LinkToTransaction = HasCandidates;
            }
            else if (LinkToTransaction && !HasCandidates)
            {
                KeepLink = true;
            }
            return;
        }
        if (!LinkToTransaction || !HasCandidates)
        {
            LinkToTransaction = near.Count > 0;
            CreatePending = !LinkToTransaction;
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            Image = await LoadImageAsync();
            Show(await receipts.PrepareAsync(_content));
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
        }
        finally
        {
            IsReading = false;
            IsBusy = false;
        }
    }

    private async Task<ImageSource?> LoadImageAsync()
    {
        try
        {
            return await preview.RenderImageAsync(_content);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            log.LogWarning(ex, "Vorschau des Kassenbons nicht darstellbar");
            return null;
        }
    }

    private void Show(ReceiptProposal proposal)
    {
        var draft = proposal.Draft;
        log.LogInformation("Kassenbon {File}: Format {Layout}, {Source}, {Items} Position(en), {Uncertain} unsicher, Summe geht auf: {Balanced}, {Candidates} passende Buchung(en)",
            _fileName, draft.Layout, draft.Source, draft.Items.Count, draft.Items.Count(i => i.IsUncertain), draft.IsBalanced, proposal.Candidates.Count);

        _showing = true;
        Merchant = draft.Merchant;
        PurchaseDate = draft.PurchaseDate.ToDateTime();
        TotalText = draft.Total is { } total ? AmountParser.Format(total) : "";
        _showing = false;
        SourceText = (draft.Source == ReceiptTextSource.PdfText ? "Text aus dem PDF" : "Texterkennung")
                     + (draft.Layout == GenericLayout ? "" : $" · Format {draft.Layout}");
        _layout = draft.Layout;
        OnPropertyChanged(nameof(FormatButtonText));
        var warnings = proposal.IsAlreadyImported
            ? draft.Warnings.Prepend("Genau diese Datei wurde schon als Kassenbon übernommen – nicht doppelt erfassen.")
            : draft.Warnings;
        WarningsText = warnings.Any() ? string.Join(" ", warnings) : null;

        Items.ReplaceWith(proposal.Items.Select(i => Track(new ReceiptItemRowViewModel(i, draft.Merchant, FindCategory(i.CategoryId), ItemsChanged,
            i.Similar?.CategoryId is { } similarCategory ? FindCategory(similarCategory) : null))));
        LinkToTransaction = false;
        ShowCandidates(proposal.Candidates);
        ItemsChanged();
    }

    private ReceiptItemRowViewModel Track(ReceiptItemRowViewModel row)
    {
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReceiptItemRowViewModel.ArticleName))
            {
                SyncArticleName(row);
            }
        };
        return row;
    }

    /// <summary>
    /// Steht ein Artikel mehrmals auf dem Bon, gilt ein neuer Name für alle seine Zeilen – es ist derselbe Artikel, der beim
    /// Speichern umbenannt wird.
    /// </summary>
    private void SyncArticleName(ReceiptItemRowViewModel source)
    {
        if (source.ArticleId is not { } id)
        {
            return;
        }
        foreach (var row in Items.Where(r => r != source && r.ArticleId == id && r.ArticleName != source.ArticleName))
        {
            row.ArticleName = source.ArticleName;
        }
    }

    private CategoryOption FindCategory(int? id) => Categories.FirstOrDefault(c => c.Id == id) ?? LookupService.NoCategory;

    private void ItemsChanged()
    {
        UpdateSum();
        ShowInheritedCategories();
    }

    /// <summary>Rabattzeilen zeigen die Kategorie der Position darüber – so teilt der Bon die Buchung beim Speichern auf.</summary>
    private void ShowInheritedCategories()
    {
        CategoryOption? above = null;
        foreach (var item in Items)
        {
            if (!item.IsDiscount)
            {
                above = item.SelectedCategory ?? LookupService.NoCategory;
            }
            else
            {
                item.InheritedCategoryText = above is null ? "Keine Position darüber" : $"Wie darüber: {above.Path}";
            }
        }
    }

    private void UpdateSum()
    {
        var items = Items.Sum(i => i.Amount ?? 0);
        var total = AmountParser.ParseOrNull(TotalText);
        IsSumBalanced = total == items;
        SumText = total is { } t
            ? $"Positionen {MoneyFormat.Format(items)} · Bon {MoneyFormat.Format(t)}"
              + (IsSumBalanced ? " ✓" : $" · Differenz {MoneyFormat.Format(t - items, signed: true)}")
            : $"Positionen {MoneyFormat.Format(items)} · Summe des Bons fehlt";
    }

    [RelayCommand]
    private void AddItem()
    {
        Items.Add(new ReceiptItemRowViewModel(null, Merchant, LookupService.NoCategory, ItemsChanged));
        ItemsChanged();
    }

    [RelayCommand]
    private void RemoveItem(ReceiptItemRowViewModel item)
    {
        Items.Remove(item);
        ItemsChanged();
    }

    [RelayCommand]
    private void ResetZoom() => Zoom = 1;

    /// <summary>
    /// Händlerformat für diesen Bon anlegen (vorbelegt mit dem erkannten Händler) oder das verwendete anpassen – ein mitgeliefertes
    /// als eigene Kopie. Danach wird der Bon mit dem Format neu gelesen; Änderungen im Dialog gehen dabei verloren.
    /// </summary>
    [RelayCommand]
    private async Task EditFormatAsync()
    {
        var current = (await receiptProfiles.GetAllAsync()).FirstOrDefault(p => p.Name == _layout);
        var merchant = Merchant.Trim();
        var template = current is null && merchant.Length > 0
            ? new ReceiptProfileInput(merchant, [merchant], [], [], [], [])
            : null;
        if (editors.EditReceiptProfile(current, template) is null)
        {
            return;
        }
        log.LogInformation("Kassenbon {File}: Format geändert, wird neu gelesen", _fileName);
        IsReading = true;
        IsBusy = true;
        try
        {
            Show(await receipts.PrepareAsync(_content));
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
        }
        finally
        {
            IsReading = false;
            IsBusy = false;
        }
    }

    protected override async Task SaveCoreAsync()
    {
        if (string.IsNullOrWhiteSpace(Merchant))
        {
            throw new DomainException("Bitte den Händler eintragen.");
        }
        var date = PurchaseDate.ToDateOnly() ?? throw new DomainException("Bitte das Kaufdatum angeben.");
        var total = AmountParser.ParseOrNull(TotalText) ?? throw new DomainException("Bitte die Summe laut Bon eintragen.");

        var input = new ReceiptInput(Merchant.Trim(), date, total, Items.Select(i => i.ToInput()).ToList(), Target());
        var recalculate = await AskRecalculateOthersAsync();
        Result = _receiptId is { } receiptId
            ? await receipts.UpdateAsync(receiptId, input, recalculate)
            : await receipts.SaveAsync(input, _content, recalculate);
        log.LogInformation("Kassenbon {File} übernommen: Bon {Receipt}, Ziel {Target}, Buchung {Transaction}",
            _fileName, Result.ReceiptId, input.Target.GetType().Name, Result.TransactionId);
        Relinked = IsEditMode && input.Target is ReceiptTarget.LinkTransaction;
        ResultMessage = Relinked
            ? $"Kassenbon mit der Buchung vom {SelectedCandidate?.Candidate.BookingDate:dd.MM.yyyy} verknüpft und die Buchung aufgeteilt."
              + (Result.RemovedPending ? " Die Vormerkung, an der er bisher hing, wurde gelöscht." : "")
            : IsEditMode ? "Kassenbon gespeichert." : input.Target switch
        {
            ReceiptTarget.LinkTransaction => $"Kassenbon übernommen – die Buchung ist nach {Items.Count} Position(en) aufgeteilt.",
            ReceiptTarget.CreatePending => "Kassenbon übernommen und als Vormerkung angelegt – der nächste Kontoauszug bucht sie.",
            _ => "Kassenbon gespeichert.",
        };
        ResultMessage += RemovedArticlesText(Result.RemovedArticles);
    }

    private static string RemovedArticlesText(IReadOnlyList<string>? names) => names switch
    {
        null or [] => "",
        [var name] => $" Der Artikel „{name}“ stand auf keinem Bon mehr und wurde entfernt.",
        _ => $" {names.Count} Artikel standen auf keinem Bon mehr und wurden entfernt: {string.Join(", ", names)}.",
    };

    /// <summary>
    /// Wurde die Kategorie bekannter Artikel geändert und stecken sie in weiteren aufgeteilten Buchungen, fragen, ob diese neu
    /// aufgeteilt werden sollen – sonst bleibt deren Aufteilung, wie sie ist.
    /// </summary>
    private async Task<bool> AskRecalculateOthersAsync()
    {
        var changed = Items.Select(i => i.ChangedArticleId).OfType<int>().Distinct().ToList();
        var others = await receipts.CountOtherLinkedAsync(changed, _receiptId);
        return others > 0 && await dialogs.ConfirmAsync("Kategorie geändert",
            $"Die Kategorie von {changed.Count} Artikel(n) ändert sich. Sie stecken in {others} weiteren Kassenbon(s) mit aufgeteilter Buchung. "
            + "Diese Buchungen auch neu nach Kategorien aufteilen?", "_Neu aufteilen");
    }

    protected override async Task SecondaryCoreAsync()
    {
        await receipts.IgnoreFileAsync(_content);
        IsIgnored = true;
        ResultMessage = "Die Datei wird nicht mehr als Kassenbon angeboten.";
        log.LogInformation("Kassenbon {File}: als „kein Kassenbon“ ignoriert", _fileName);
    }

    private ReceiptTarget Target()
    {
        if (IsEditMode && !LinkToTransaction)
        {
            return new ReceiptTarget.KeepLink();
        }
        if (LinkToTransaction)
        {
            return new ReceiptTarget.LinkTransaction(SelectedCandidate?.Candidate.TransactionId
                                                     ?? throw new DomainException("Bitte eine Buchung wählen."));
        }
        if (CreatePending)
        {
            return new ReceiptTarget.CreatePending(SelectedAccount?.Id ?? throw new DomainException("Bitte ein Konto für die Vormerkung wählen."));
        }
        throw new DomainException("Bitte die passende Buchung wählen oder eine Vormerkung anlegen.");
    }
}
