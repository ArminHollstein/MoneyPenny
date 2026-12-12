using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.Infrastructure.Security;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Platform;
using MoneyPenny.Platform.Logging;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.App.ViewModels;

/// <summary>Ein Kassenbon-Format in den Einstellungen; mitgelieferte lassen sich nur kopieren.</summary>
public sealed record ReceiptProfileRow(Domain.Receipts.ReceiptProfile Profile)
{
    public string Name => Profile.Name;
    public bool IsBuiltIn => Profile.IsBuiltIn;
    public bool IsOwn => !Profile.IsBuiltIn;

    public string Detail => $"Erkennt: {string.Join(", ", Profile.Keywords)}" + (IsBuiltIn ? " · mitgeliefert" : "");
}

public sealed partial class SettingsViewModel(
    ThemeService themes,
    AppSettingsStore settings,
    BankService banks,
    IBackupService backup,
    IDatabaseSession database,
    EditorLauncher editors,
    FileLoggerProvider logging,
    WindowsHelloVault hello,
    Infrastructure.Receipts.ReceiptInbox receiptInbox,
    Application.Receipts.ReceiptService receipts,
    Application.Receipts.ReceiptProfileService receiptProfiles,
    Infrastructure.Updates.UpdateChecker updates,
    DialogService dialogs) : PageViewModel(dialogs)
{
    private const int MinimumPasswordLength = 8;

    public ObservableCollection<Bank> Banks { get; } = [];

    /// <summary>Eigene Kassenbon-Formate, danach die mitgelieferten.</summary>
    public ObservableCollection<ReceiptProfileRow> ReceiptProfiles { get; } = [];

    public IReadOnlyList<Option<int>> AutoLockOptions { get; } =
    [
        new(0, "Nie"),
        new(5, "Nach 5 Minuten"),
        new(15, "Nach 15 Minuten"),
        new(30, "Nach 30 Minuten"),
        new(60, "Nach 1 Stunde"),
    ];

    [ObservableProperty]
    public partial Option<int>? SelectedAutoLock { get; set; }

    public IReadOnlyList<Option<decimal>> UnusualThresholdOptions { get; } =
    [
        new(250m, "ab 250 €"),
        new(500m, "ab 500 €"),
        new(1000m, "ab 1.000 €"),
        new(2000m, "ab 2.000 €"),
        new(5000m, "ab 5.000 €"),
    ];

    [ObservableProperty]
    public partial Option<decimal>? SelectedUnusualThreshold { get; set; }

    /// <summary>Größe der Datenbank und Anteil der Bon-Bilder – Bilder machen sie (und jedes Backup) größer.</summary>
    [ObservableProperty]
    public partial string? StorageText { get; set; }

    private async Task LoadStorageAsync()
    {
        var file = new System.IO.FileInfo(database.DatabasePath);
        if (!file.Exists)
        {
            StorageText = null;
            return;
        }
        var (images, imageBytes) = await receipts.GetImageStorageAsync();
        StorageText = $"Größe {FormatSize(file.Length)}"
                      + (images > 0 ? $", davon {images} Bon-Bild(er) mit {FormatSize(imageBytes)}" : "");
    }

    private static string FormatSize(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / (1024d * 1024):0.0} MB".Replace('.', ',')
        : $"{Math.Max(1, bytes / 1024)} KB";

    /// <summary>Bon-Ordner überwachen: neue Fotos und PDFs werden gemeldet.</summary>
    [ObservableProperty]
    public partial bool WatchReceiptFolder { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReceiptFolderText))]
    public partial string? ReceiptFolder { get; set; }

    public string ReceiptFolderText => ReceiptFolder ?? "Noch kein Ordner gewählt";

    partial void OnWatchReceiptFolderChanged(bool value)
    {
        if (value == settings.Current.WatchReceiptFolder)
        {
            return;
        }
        if (value && ReceiptFolder is null && !AskReceiptFolder())
        {
            WatchReceiptFolder = false;
            return;
        }
        settings.Current.WatchReceiptFolder = value;
        settings.Save();
        receiptInbox.Restart();
    }

    [RelayCommand]
    private void ChooseReceiptFolder()
    {
        if (AskReceiptFolder() && WatchReceiptFolder)
        {
            receiptInbox.Restart();
        }
    }

    private bool AskReceiptFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Bon-Ordner wählen", InitialDirectory = ReceiptFolder ?? "" };
        if (dialog.ShowDialog(System.Windows.Application.Current.MainWindow) != true)
        {
            return false;
        }
        ReceiptFolder = dialog.FolderName;
        settings.Current.ReceiptFolder = ReceiptFolder;
        settings.Save();
        return true;
    }

    /// <summary>Vorsorgeverträge zählen auf der Übersicht im Nettovermögen mit.</summary>
    [ObservableProperty]
    public partial bool PensionInNetWorth { get; set; }

    partial void OnPensionInNetWorthChanged(bool value)
    {
        if (value != settings.Current.PensionInNetWorth)
        {
            settings.Current.PensionInNetWorth = value;
            settings.Save();
        }
    }

    /// <summary>Kurse online abrufen erlaubt (dabei gehen die ISINs an die Kursquelle).</summary>
    [ObservableProperty]
    public partial bool OnlinePricesAllowed { get; set; }

    /// <summary>Auf diesem PC ist Windows Hello eingerichtet (PIN, Fingerabdruck oder Gesicht).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HelloStatusText))]
    public partial bool IsHelloSupported { get; set; }

    public bool IsHelloEnabled => hello.IsEnabled;

    public string HelloStatusText => !IsHelloSupported
        ? "Auf diesem PC ist Windows Hello nicht eingerichtet – in Windows unter Einstellungen → Konten → Anmeldeoptionen."
        : IsHelloEnabled
            ? "Eingerichtet: Beim Start und nach der Sperre reichen PIN, Fingerabdruck oder Gesicht. Das Passwort bleibt als Rückfallweg."
            : "Statt des Passworts mit PIN, Fingerabdruck oder Gesicht entsperren.";

    public IReadOnlyList<Option<AppTheme>> Themes { get; } =
    [
        new(AppTheme.System, "Wie Windows"),
        new(AppTheme.Light, "Hell"),
        new(AppTheme.Dark, "Dunkel"),
    ];

    public string DatabasePath => database.DatabasePath;
    public string Version => AppVersion.Text;
    public string LogFolder => AppPaths.LogFolder;

    [ObservableProperty]
    public partial Option<AppTheme>? SelectedTheme { get; set; }

    [ObservableProperty]
    public partial string LastBackupText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsBackupOverdue { get; set; }

    [ObservableProperty]
    public partial string CurrentPassword { get; set; } = "";

    [ObservableProperty]
    public partial string NewPassword { get; set; } = "";

    [ObservableProperty]
    public partial string ConfirmPassword { get; set; } = "";

    protected override async Task LoadAsync()
    {
        SelectedTheme = Themes.First(t => t.Value == themes.Current);
        SelectedAutoLock = AutoLockOptions.FirstOrDefault(o => o.Value == settings.Current.AutoLockMinutes)
                           ?? new Option<int>(settings.Current.AutoLockMinutes, $"Nach {settings.Current.AutoLockMinutes} Minuten");
        SelectedUnusualThreshold = UnusualThresholdOptions.FirstOrDefault(o => o.Value == settings.Current.UnusualAmountThreshold)
                                   ?? new Option<decimal>(settings.Current.UnusualAmountThreshold, $"ab {MoneyFormat.Format(settings.Current.UnusualAmountThreshold)}");
        OnlinePricesAllowed = settings.Current.OnlinePricesAllowed;
        PensionInNetWorth = settings.Current.PensionInNetWorth;
        UpdateCheckAllowed = settings.Current.UpdateCheckAllowed == true;
        ReceiptFolder = settings.Current.ReceiptFolder;
        WatchReceiptFolder = settings.Current.WatchReceiptFolder;
        await LoadStorageAsync();
        IsHelloSupported = await WindowsHelloVault.IsSupportedAsync();
        OnPropertyChanged(nameof(IsHelloEnabled));
        OnPropertyChanged(nameof(HelloStatusText));
        UpdateBackupInfo();
        Banks.Clear();
        foreach (var bank in await banks.GetAllAsync())
        {
            Banks.Add(bank);
        }
        ReceiptProfiles.ReplaceWith((await receiptProfiles.GetAllAsync()).Select(p => new ReceiptProfileRow(p)));
    }

    partial void OnSelectedThemeChanged(Option<AppTheme>? value)
    {
        if (value is not null && value.Value != themes.Current)
        {
            themes.Apply(value.Value);
        }
    }

    /// <summary>Beim Start bei GitHub nach einer neuen Version fragen (dabei gehen nur Anfrage und Programmversion hinaus).</summary>
    [ObservableProperty]
    public partial bool UpdateCheckAllowed { get; set; }

    partial void OnUpdateCheckAllowedChanged(bool value)
    {
        if (value != (settings.Current.UpdateCheckAllowed == true))
        {
            settings.Current.UpdateCheckAllowed = value;
            settings.Save();
        }
    }

    /// <summary>Sofort nachsehen – auch bei ausgeschalteter Automatik; der Klick ist die Einwilligung für diesen Abruf.</summary>
    [RelayCommand]
    private Task CheckForUpdatesAsync() => updates.CheckNowAsync();

    [RelayCommand]
    private void OpenThirdPartyNotices()
    {
        if (!ThirdPartyNotices.TryOpen())
        {
            Dialogs.ShowInfo("Lizenzhinweise nicht gefunden",
                $@"{ThirdPartyNotices.FileName} liegt nur der installierten Version bei (erzeugt von build\publish.ps1).");
        }
    }

    partial void OnOnlinePricesAllowedChanged(bool value)
    {
        if (value != settings.Current.OnlinePricesAllowed)
        {
            settings.Current.OnlinePricesAllowed = value;
            settings.Save();
        }
    }

    partial void OnSelectedAutoLockChanged(Option<int>? value)
    {
        if (value is not null && value.Value != settings.Current.AutoLockMinutes)
        {
            settings.Current.AutoLockMinutes = value.Value;
            settings.Save();
        }
    }

    partial void OnSelectedUnusualThresholdChanged(Option<decimal>? value)
    {
        if (value is not null && value.Value != settings.Current.UnusualAmountThreshold)
        {
            settings.Current.UnusualAmountThreshold = value.Value;
            settings.Save();
        }
    }

    /// <summary>Schalter „Mit Windows Hello entsperren“: einrichten (mit Passwort-Bestätigung) bzw. ausschalten.</summary>
    [RelayCommand]
    private async Task ToggleHelloAsync()
    {
        if (hello.IsEnabled)
        {
            await hello.DisableAsync();
            Dialogs.ShowSuccess("Windows Hello ausgeschaltet – MoneyPenny wird wieder nur mit Passwort entsperrt.");
        }
        else if (editors.SetUpWindowsHello())
        {
            Dialogs.ShowSuccess("Windows Hello ist eingerichtet. Beim nächsten Start reichen PIN, Fingerabdruck oder Gesicht.");
        }
        // Schalterstellung immer aus dem tatsächlichen Zustand übernehmen (auch nach Abbruch).
        OnPropertyChanged(nameof(IsHelloEnabled));
        OnPropertyChanged(nameof(HelloStatusText));
    }

    [RelayCommand]
    private async Task NewBankAsync()
    {
        if (editors.EditBank(null))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditBankAsync(Bank bank)
    {
        if (editors.EditBank(bank))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task DeleteBankAsync(Bank bank)
    {
        if (await Dialogs.ConfirmAsync("Bank löschen", $"„{bank.Name}“ löschen?", "_Löschen", destructive: true))
        {
            await RunAsync(async () =>
            {
                await banks.DeleteAsync(bank.Id);
                await LoadAsync();
            });
        }
    }

    [RelayCommand]
    private async Task NewReceiptProfileAsync()
    {
        if (editors.EditReceiptProfile(null) is not null)
        {
            await RunAsync(LoadAsync);
        }
    }

    /// <summary>Eigenes Format bearbeiten; ein mitgeliefertes öffnet als Kopie zum Anpassen.</summary>
    [RelayCommand]
    private async Task EditReceiptProfileAsync(ReceiptProfileRow row)
    {
        if (editors.EditReceiptProfile(row.Profile) is not null)
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task DeleteReceiptProfileAsync(ReceiptProfileRow row)
    {
        if (await Dialogs.ConfirmAsync("Kassenbon-Format löschen",
                $"„{row.Name}“ löschen? Gespeicherte Bons bleiben, wie sie sind; neue werden mit den übrigen Formaten gelesen.", "Löschen",
                destructive: true))
        {
            await RunAsync(async () =>
            {
                await receiptProfiles.DeleteAsync(row.Profile.Id);
                await LoadAsync();
            });
        }
    }

    [RelayCommand]
    private async Task CreateBackupAsync()
    {
        var target = Dialogs.AskSaveFile("Datensicherung speichern",
            $"MoneyPenny-Backup-{DateTime.Now:yyyy-MM-dd_HHmm}.mpbak",
            "MoneyPenny-Backup (*.mpbak)|*.mpbak", settings.Current.LastBackupFolder);
        if (target is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await backup.CreateBackupAsync(target);
            settings.Current.LastBackupAt = DateTime.Now;
            settings.Current.LastBackupFolder = Path.GetDirectoryName(target);
            settings.Save();
            UpdateBackupInfo();
            Dialogs.ShowSuccess($"Backup gespeichert: {Path.GetFileName(target)}. Es ist mit deinem Passwort verschlüsselt.");
        });
    }

    /// <summary>Nach dem Einspielen neu starten: Alle Seiten laden dann den eingespielten Stand, die Anmeldung braucht dessen Passwort.</summary>
    [RelayCommand]
    private void RestoreBackup()
    {
        if (editors.RestoreBackup())
        {
            AppRestart.Restart(database.DatabasePath, database.LastRestoreCopy);
        }
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        if (NewPassword.Length < MinimumPasswordLength)
        {
            Dialogs.ShowError($"Das neue Passwort muss mindestens {MinimumPasswordLength} Zeichen haben.");
            return;
        }
        if (NewPassword != ConfirmPassword)
        {
            Dialogs.ShowError("Die beiden neuen Passwörter stimmen nicht überein.");
            return;
        }

        if (await database.ChangePasswordAsync(CurrentPassword, NewPassword))
        {
            var helloRenewed = hello.IsEnabled && await RenewHelloAsync(NewPassword);
            CurrentPassword = NewPassword = ConfirmPassword = "";
            Dialogs.ShowSuccess("Passwort geändert. Ältere Backups bleiben mit dem alten Passwort verschlüsselt."
                                + (helloRenewed ? " Windows Hello wurde auf das neue Passwort umgestellt." : ""));
            OnPropertyChanged(nameof(IsHelloEnabled));
            OnPropertyChanged(nameof(HelloStatusText));
        }
        else
        {
            Dialogs.ShowError("Das aktuelle Passwort ist falsch.");
        }
    }

    /// <summary>Hinterlegt das neue Passwort für Hello (mit Hello-Dialog); bei Abbruch wird Hello ausgeschaltet statt veraltet zu bleiben.</summary>
    private async Task<bool> RenewHelloAsync(string newPassword)
    {
        if (await hello.EnableAsync(newPassword))
        {
            return true;
        }
        await hello.DisableAsync();
        Dialogs.ShowInfo("Windows Hello ausgeschaltet", "Die Bestätigung mit Windows Hello wurde abgebrochen. Du kannst Hello unter „Sicherheit“ neu einrichten.");
        return false;
    }

    [RelayCommand]
    private void OpenDataFolder() => Explorer.ShowFile(database.DatabasePath);

    [RelayCommand]
    private void OpenLogFolder() => Explorer.ShowFile(logging.CurrentFile);

    /// <summary>Heutiges Protokoll in die Zwischenablage – zum Weitergeben bei der Fehlersuche (IBANs sind bereits gekürzt).</summary>
    [RelayCommand]
    private void CopyLog()
    {
        if (!File.Exists(logging.CurrentFile))
        {
            Dialogs.ShowInfo("Kein Protokoll", "Heute wurde noch nichts protokolliert.");
            return;
        }
        string text;
        using (var stream = new FileStream(logging.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(stream))
        {
            text = reader.ReadToEnd();
        }
        System.Windows.Clipboard.SetText(text);
        Dialogs.ShowSuccess("Das heutige Protokoll ist in der Zwischenablage.");
    }

    private void UpdateBackupInfo()
    {
        var last = settings.Current.LastBackupAt;
        LastBackupText = last is { } at ? $"Letztes Backup: {at:dd.MM.yyyy HH:mm} Uhr" : "Noch kein Backup erstellt.";
        IsBackupOverdue = last is null || last < DateTime.Now.AddDays(-30);
    }
}
