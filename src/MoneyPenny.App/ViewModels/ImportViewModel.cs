using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.App.ViewModels;

public sealed partial class ImportViewModel : PageViewModel
{
    private readonly ImportService _imports;
    private readonly ImportProfileService _profiles;
    private readonly LookupService _lookup;
    private readonly EditorLauncher _editors;
    private readonly AppNavigator _navigator;
    private readonly AppSettingsStore _settings;
    private readonly PendingReminder _pendingReminder;
    private byte[]? _content;
    private ImportPreview? _preview;
    private readonly ILogger<ImportViewModel> _log;
    private bool _suppressPreview;
    private IReadOnlyDictionary<int, DateOnly> _importedUntil = new Dictionary<int, DateOnly>();

    public ImportViewModel(ImportService imports, ImportProfileService profiles, LookupService lookup, EditorLauncher editors, AppNavigator navigator,
        AppSettingsStore settings, PendingReminder pendingReminder, DialogService dialogs, ILogger<ImportViewModel> log)
        : base(dialogs)
    {
        _pendingReminder = pendingReminder;
        _navigator = navigator;
        _settings = settings;
        _log = log;
        _imports = imports;
        _profiles = profiles;
        _lookup = lookup;
        _editors = editors;
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = item => ShowDuplicates || ((ImportRowViewModel)item).Row.Status != ImportRowStatus.Duplicate;
        Mapping.Changed += () => _ = RunAsync(() => BuildPreviewAsync(Mapping.CurrentColumns));
        Mapping.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportMappingViewModel.CanImport))
            {
                ImportCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(NeedsMappingConfirmation));
            }
        };
    }

    public ImportMappingViewModel Mapping { get; } = new();

    public ObservableCollection<ImportProfile> Profiles { get; } = [];
    public ObservableCollection<AccountOption> Accounts { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<ImportRowViewModel> Rows { get; } = [];
    public ObservableCollection<ImportBatchSummary> History { get; } = [];

    /// <summary>Stand je Konto vor dem nächsten Export: bis wann schon importiert ist.</summary>
    public ObservableCollection<ImportedUntilRow> ImportStatus { get; } = [];
    public bool ShowImportStatus => ImportStatus.Count > 0 && !HasFile;

    /// <summary>Für das gewählte Konto: ab welchem Datum der nächste Export der Bank beginnen sollte.</summary>
    public string? ImportedUntilText => SelectedAccount?.Id is { } id && _importedUntil.TryGetValue(id, out var date)
        ? $"Bisher importiert bis {date:dd.MM.yyyy} – den nächsten Export der Bank ab diesem Tag wählen (Doppeltes wird erkannt)."
        : SelectedAccount is null ? null : "Für dieses Konto wurde noch nichts importiert.";
    public ICollectionView RowsView { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFile), nameof(ShowImportStatus))]
    public partial string? FileName { get; set; }

    [ObservableProperty]
    public partial ImportProfile? SelectedProfile { get; set; }

    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview), nameof(ShowMapping))]
    public partial string? SummaryText { get; set; }

    /// <summary>Die Datei ist ein PDF-Kontoauszug: kein Importprofil, keine Spaltenzuordnung.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesProfile), nameof(ShowMapping), nameof(NeedsMappingConfirmation))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial bool IsPdfStatement { get; set; }

    /// <summary>Hinweis auf weitere Konten im selben PDF-Auszug (Sparkonten).</summary>
    [ObservableProperty]
    public partial string? OtherAccountsText { get; set; }

    [ObservableProperty]
    public partial string? EncodingText { get; set; }

    /// <summary>Die Datei enthält bereits beschädigte Umlaute (�) – meist nach Bearbeiten in einem Editor.</summary>
    [ObservableProperty]
    public partial bool HasDamagedCharacters { get; set; }

    [ObservableProperty]
    public partial string? DamagedWordsText { get; set; }

    [RelayCommand]
    private async Task RepairUmlautsAsync()
    {
        if (_preview is { DamagedWords.Count: > 0 } preview && _editors.RepairUmlautsForImport(preview.DamagedWords))
        {
            await RunAsync(() => BuildPreviewAsync(Mapping.IsConfirmed ? null : Mapping.CurrentColumns));
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial int SelectedCount { get; set; }

    [ObservableProperty]
    public partial bool ShowDuplicates { get; set; }

    [ObservableProperty]
    public partial bool CreateCheckpoint { get; set; } = true;

    [ObservableProperty]
    public partial bool ApplyOpeningBalance { get; set; } = true;

    [ObservableProperty]
    public partial string? CheckpointText { get; set; }

    [ObservableProperty]
    public partial string? OpeningText { get; set; }

    public bool HasFile => FileName is not null;
    public bool HasPreview => SummaryText is not null;
    public bool UsesProfile => !IsPdfStatement;
    public bool ShowMapping => HasPreview && UsesProfile;
    public bool NeedsMappingConfirmation => UsesProfile && !Mapping.CanImport;

    protected override async Task LoadAsync()
    {
        _suppressPreview = true;
        try
        {
            var profileId = SelectedProfile?.Id;
            var accountId = SelectedAccount?.Id;
            Replace(Profiles, await _profiles.GetAllAsync());
            Replace(Accounts, await _lookup.GetAccountsAsync());
            Replace(Categories, [LookupService.NoCategory, .. await _lookup.GetCategoriesAsync()]);
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == profileId) ?? Profiles.FirstOrDefault();
            SelectedAccount = Accounts.FirstOrDefault(a => a.Id == accountId);
            Replace(History, await _imports.GetHistoryAsync());
            await LoadImportStatusAsync();
        }
        finally
        {
            _suppressPreview = false;
        }
    }

    private async Task LoadImportStatusAsync()
    {
        _importedUntil = await _imports.GetImportedUntilAsync();
        Replace(ImportStatus, Accounts
            .Where(a => a.Id is { } id && _importedUntil.ContainsKey(id))
            .Select(a => new ImportedUntilRow(a.Name, _importedUntil[a.Id!.Value]))
            .OrderBy(r => r.Date));
        OnPropertyChanged(nameof(ShowImportStatus));
        OnPropertyChanged(nameof(ImportedUntilText));
    }

    [RelayCommand]
    private async Task ChooseFileAsync()
    {
        var path = Dialogs.AskOpenFile("Kontoauszug wählen", "Kontoauszüge (*.csv;*.pdf)|*.csv;*.pdf|Alle Dateien (*.*)|*.*");
        if (path is not null)
        {
            await LoadFileAsync(path);
        }
    }

    /// <summary>Liest eine Datei ein, erkennt Profil und Konto und erstellt die Vorschau (auch per Drag &amp; Drop).</summary>
    public Task LoadFileAsync(string path) => RunAsync(async () =>
    {
        _content = await File.ReadAllBytesAsync(path);
        FileName = Path.GetFileName(path);

        var detection = await _imports.DetectAsync(_content, FileName);
        _suppressPreview = true;
        IsPdfStatement = detection.IsPdfStatement;
        if (detection.Profile is { } profile)
        {
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == profile.Id) ?? SelectedProfile;
        }
        if (detection.AccountId is { } accountId)
        {
            SelectedAccount = Accounts.FirstOrDefault(a => a.Id == accountId);
        }
        _suppressPreview = false;

        if (StatementFile.IsPdf(_content) && !detection.IsPdfStatement)
        {
            ClearPreview();
            Dialogs.ShowWarning("Kein Kontoauszug",
                "Das PDF ist kein bekannter Kontoauszug. Depot-Belege (Abrechnungen, Depotauszüge) einfach auf diese Seite oder die Depotseite ziehen – sie landen dann im Beleg-Import.");
            return;
        }
        if (detection.Profile is null && !detection.IsPdfStatement)
        {
            ClearPreview();
            Dialogs.ShowWarning("Format nicht erkannt",
                "Keines der Importprofile passt zu dieser Datei. Lege über „Neues Profil“ eine Spaltenzuordnung an.");
            return;
        }
        if (detection.Iban is not null && detection.AccountId is null)
        {
            Dialogs.ShowInfo("Konto nicht erkannt", $"Zur IBAN {Domain.Banking.Iban.Format(detection.Iban)} gibt es noch kein Konto – bitte auswählen oder anlegen.");
        }
        await BuildPreviewAsync();
    });

    partial void OnSelectedProfileChanged(ImportProfile? value) => RebuildPreviewUnlessSuppressed();
    partial void OnSelectedAccountChanged(AccountOption? value)
    {
        OnPropertyChanged(nameof(ImportedUntilText));
        RebuildPreviewUnlessSuppressed();
    }
    partial void OnShowDuplicatesChanged(bool value) => RowsView.Refresh();

    [RelayCommand(CanExecute = nameof(CanImport))]
    private Task ImportAsync() => RunAsync(async () =>
    {
        if (_preview is null)
        {
            return;
        }

        var decisions = Rows.Where(r => r.IsSelected).Select(r => r.ToDecision()).ToList();
        var result = await _imports.ImportAsync(_preview, decisions,
            new ImportOptions(CreateCheckpoint && CheckpointText is not null, ApplyOpeningBalance && _preview.CanApplyOpening,
                _settings.Current.UnusualAmountThreshold));
        LogImport(_preview, decisions.Count, result);

        var message = $"{result.Imported} Buchung(en) übernommen" +
                      (result.PendingBooked > 0 ? $", davon {result.PendingBooked} Vormerkung(en) gebucht" : "") +
                      (result.TransferSidesCompleted > 0 ? $", davon {result.TransferSidesCompleted} vorhandene Umbuchung(en) ergänzt" : "") +
                      (result.TransfersLinked > 0 ? $", {result.TransfersLinked} Umbuchung(en) verknüpft" : "") +
                      (result.CounterpartsCreated > 0
                          ? $", davon {result.CounterpartsCreated} mit neu angelegter Gegenbuchung auf {string.Join(", ", result.CounterpartAccounts)}"
                          : "") + ".";
        var show = result.TransactionIds.Count == 0
            ? null
            : _navigator.ShowTransactionsAction(result.TransactionIds, $"{result.TransactionIds.Count} importierte Buchung(en) aus {_preview.FileName}");
        if (UnusualBookingText.Describe(result.Unusual) is { } unusualText)
        {
            // Eine Meldung ersetzt die vorige im Snackbar – deshalb gemeinsam; „Anzeigen“ führt dann zu den auffälligen Buchungen.
            message += $" Auffällig: {unusualText}.";
            show = _navigator.ShowTransactionsAction(result.Unusual.Select(u => u.Booking.TransactionId).ToList(),
                $"Auffällige Buchungen aus {_preview.FileName}");
        }
        if (result.Reconciliation is { IsBalanced: false } r)
        {
            Dialogs.ShowWarning("Import fertig – Saldo weicht ab",
                $"{message} Der berechnete Saldo weicht um {MoneyFormat.Format(r.Difference, signed: true)} vom Saldo der Datei ab. " +
                (result.Hints.Count > 0
                    ? ReconciliationDiagnosis.Describe(result.Hints)
                    : "Fehlen ältere Buchungen oder stimmt der Anfangssaldo nicht?"), show);
        }
        else if (result.Unusual.Count > 0)
        {
            Dialogs.ShowInfo("Import fertig – bitte prüfen",
                message + (result.Reconciliation is not null ? " Der Saldo stimmt mit der Datei überein." : ""), show);
        }
        else
        {
            Dialogs.ShowSuccess(message + (result.Reconciliation is not null ? " Der Saldo stimmt mit der Datei überein." : ""), show);
        }

        ClearPreview();
        FileName = null;
        _content = null;
        Replace(History, await _imports.GetHistoryAsync());
        await LoadImportStatusAsync();
        await _pendingReminder.CheckAsync();
    });

    [RelayCommand]
    private async Task UndoAsync(ImportBatchSummary batch)
    {
        if (!await Dialogs.ConfirmAsync("Import rückgängig machen", UndoQuestion(batch), "_Rückgängig machen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            var undo = await _imports.UndoAsync(batch.Id);
            _log.LogInformation("Import {Batch} ({File}, {Account}) rückgängig gemacht: {Removed} Buchung(en) entfernt, {Restored} Vormerkung(en) wiederhergestellt",
                batch.Id, batch.FileName, batch.AccountName, undo.Removed, undo.PendingRestored);
            Dialogs.ShowSuccess($"{undo.Removed} Buchung(en) entfernt" +
                                (undo.PendingRestored > 0 ? $", {undo.PendingRestored} wieder als Vormerkung(en) offen" : "") +
                                (undo.ReceiptsKept > 0 ? $", {undo.ReceiptsKept} mit Kassenbon als Vormerkung behalten – der nächste Import bucht sie wieder." : "."));
            Replace(History, await _imports.GetHistoryAsync());
            await LoadImportStatusAsync();
            if (_content is not null)
            {
                await BuildPreviewAsync();
            }
        });
    }

    private static string UndoQuestion(ImportBatchSummary batch)
    {
        var removed = batch.RemainingTransactions - batch.PendingBooked;
        var question = $"{removed} Buchung(en) aus „{batch.FileName}“ ({batch.AccountName}) entfernen?";
        if (batch.PendingBooked > 0)
        {
            question += $" {batch.PendingBooked} damit gebuchte Vormerkung(en) werden wieder zu Vormerkungen im Stand vor dem Import.";
        }
        return question + " Buchungen mit Kassenbon bleiben als Vormerkung erhalten, damit der Bon nicht verloren geht."
                        + " Von Hand geänderte Kategorien gehen dabei verloren.";
    }

    [RelayCommand]
    private void SelectAll(bool select)
    {
        foreach (var row in Rows.Where(r => r.CanImport && RowsView.Filter(r)))
        {
            row.IsSelected = select;
        }
    }

    [RelayCommand]
    private async Task NewProfileAsync() => await EditProfileCoreAsync(null);

    [RelayCommand]
    private async Task EditProfileAsync()
    {
        if (SelectedProfile is not null)
        {
            await EditProfileCoreAsync(SelectedProfile);
        }
    }

    private async Task EditProfileCoreAsync(ImportProfile? profile)
    {
        var savedId = await _editors.EditImportProfileAsync(profile, _content);
        if (savedId is null)
        {
            return;
        }
        _suppressPreview = true;
        Replace(Profiles, await _profiles.GetAllAsync());
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == savedId);
        _suppressPreview = false;
        if (_content is not null)
        {
            await RunAsync(BuildPreviewAsync);
        }
    }

    /// <summary>Importieren erst, wenn etwas ausgewählt ist und die Spaltenzuordnung bekannt oder bestätigt ist.</summary>
    private bool CanImport() => SelectedCount > 0 && (IsPdfStatement || Mapping.CanImport);

    private void RebuildPreviewUnlessSuppressed()
    {
        if (!_suppressPreview && _content is not null)
        {
            _ = RunAsync(BuildPreviewAsync);
        }
    }

    private Task BuildPreviewAsync() => BuildPreviewAsync(columnOverride: null);

    /// <param name="columnOverride">Vom Nutzer umgestellte Zuordnung; <c>null</c> = bestätigte bzw. erkannte Zuordnung.</param>
    private async Task BuildPreviewAsync(CsvColumns? columnOverride)
    {
        if (_content is null || (SelectedProfile is null && !IsPdfStatement) || SelectedAccount?.Id is not { } accountId)
        {
            ClearPreview();
            return;
        }

        _preview = IsPdfStatement
            ? await _imports.PreviewPdfAsync(FileName!, _content, accountId)
            : await _imports.PreviewAsync(FileName!, _content, SelectedProfile!.Id, accountId, columnOverride);
        if (_preview.Mapping is { } mapping)
        {
            Mapping.Load(mapping, keepAcceptance: columnOverride is not null);
        }
        Rows.Clear();
        foreach (var row in _preview.Rows)
        {
            var category = Categories.FirstOrDefault(c => c.Id == row.SuggestedCategoryId) ?? LookupService.NoCategory;
            Rows.Add(new ImportRowViewModel(row, category, UpdateSelectedCount));
        }

        EncodingText = IsPdfStatement ? "PDF-Kontoauszug" : $"Zeichensatz: {_preview.EncodingName}";
        OtherAccountsText = _preview.OtherIbansInFile.Count == 0
            ? null
            : $"Hier wird nur das gewählte Konto importiert. Ebenfalls im Auszug: {string.Join(", ", _preview.OtherIbansInFile.Select(Domain.Banking.Iban.Format))} – "
              + "dafür oben das jeweilige Konto wählen und erneut importieren.";
        HasDamagedCharacters = _preview.DamagedWords.Count > 0;
        DamagedWordsText = HasDamagedCharacters
            ? $"{_preview.DamagedWords.Count} Wort/Wörter mit beschädigten Umlauten, z. B. {string.Join(", ", _preview.DamagedWords.Take(3).Select(w => w.Word))}."
            : null;
        SummaryText = string.Join(" · ", new[]
        {
            $"{_preview.Count(ImportRowStatus.New)} neu",
            Plural(_preview.Count(ImportRowStatus.Duplicate), "schon importiert"),
            Plural(_preview.Count(ImportRowStatus.PossibleDuplicate), "mögliche Dublette(n)"),
            Plural(_preview.Count(ImportRowStatus.Invalid), "fehlerhaft"),
            Plural(_preview.Count(ImportRowStatus.DepotBooking), "ergänzt Depot-Buchung(en)"),
            Plural(_preview.Count(ImportRowStatus.TransferSide), "ergänzt Umbuchung(en)"),
            Plural(_preview.Rows.Count(r => r.Transfer is not null), "Umbuchung(en) erkannt"),
            Plural(_preview.Rows.Count(r => r.Pending is not null), "Vormerkung(en) erkannt"),
            Plural(_preview.Rows.Count(r => r.HistorySuggestion is not null), "Kategorie(n) aus dem Verlauf vorgeschlagen"),
        }.Where(s => s is not null));

        CheckpointText = _preview.ClosingBalance is { } c
            ? $"Saldo laut Datei am {c.Date:dd.MM.yyyy}: {MoneyFormat.Format(c.Balance)} – als Saldenabgleich speichern"
            : null;
        OpeningText = DescribeOpening(_preview);
        _log.LogInformation("Vorschau {File} · Profil {Profile} · Konto {Account}: {Summary}; Saldo laut Datei {Closing}; Anfang laut Datei {Opening}; Anfang des Kontos {AccountOpening}",
            _preview.FileName, IsPdfStatement ? "PDF-Kontoauszug" : SelectedProfile?.Name, SelectedAccount?.Name, SummaryText,
            _preview.ClosingBalance, _preview.OpeningBalance, _preview.AccountOpening);
        UpdateSelectedCount();
    }

    /// <summary>
    /// Angebot, den Anfang des Kontos aus der Datei zu übernehmen: bei leerem Konto, oder wenn die Datei vor den
    /// bisherigen Anfang zurückreicht – dann mit Hinweis, ob sie nahtlos an den bisherigen Anfangssaldo anschließt.
    /// </summary>
    private static string? DescribeOpening(ImportPreview preview)
    {
        if (!preview.CanApplyOpening || preview.OpeningBalance is not { } o)
        {
            return null;
        }
        var take = $"Anfangssaldo {MoneyFormat.Format(o.Balance)} zum {o.Date:dd.MM.yyyy} aus der Datei übernehmen";
        if (preview.AccountIsEmpty)
        {
            return $"Konto ist noch leer: {take}";
        }

        var before = $"Die Datei reicht vor den bisherigen Anfang ({preview.AccountOpening.Date:dd.MM.yyyy}) zurück: {take}";
        return preview.FileBalanceBeforeAccountOpening is { } fileBalance && fileBalance != preview.AccountOpening.Balance
            ? $"{before}. Achtung: Laut Datei betrug der Saldo vor dem bisherigen Anfang {MoneyFormat.Format(fileBalance)}, " +
              $"als Anfangssaldo ist {MoneyFormat.Format(preview.AccountOpening.Balance)} hinterlegt."
            : $"{before} – schließt nahtlos an.";
    }

    private void LogImport(ImportPreview preview, int selected, ImportResult result)
    {
        _log.LogInformation("Import {File}: {Selected} ausgewählt, {Imported} übernommen, {Linked} Umbuchung(en) verknüpft, Batch {Batch}",
            preview.FileName, selected, result.Imported, result.TransfersLinked, result.BatchId);
        if (result.Reconciliation is { } r)
        {
            _log.Log(r.IsBalanced ? LogLevel.Information : LogLevel.Warning,
                "Saldenabgleich {Date:dd.MM.yyyy}: laut Datei {Statement}, berechnet {Calculated}, Differenz {Difference}",
                r.Date, r.StatementBalance, r.CalculatedBalance, r.Difference);
        }
        foreach (var hint in result.Hints)
        {
            _log.LogWarning("Mögliche Ursache{Exact}: {Hint}", hint.Explains ? " (erklärt die Abweichung genau)" : "", hint.Text);
        }
    }

    private void ClearPreview()
    {
        _preview = null;
        Rows.Clear();
        SummaryText = null;
        EncodingText = null;
        HasDamagedCharacters = false;
        CheckpointText = null;
        OpeningText = null;
        OtherAccountsText = null;
        UpdateSelectedCount();
    }

    private void UpdateSelectedCount() => SelectedCount = Rows.Count(r => r.IsSelected);

    private static string? Plural(int count, string text) => count == 0 ? null : $"{count} {text}";

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
