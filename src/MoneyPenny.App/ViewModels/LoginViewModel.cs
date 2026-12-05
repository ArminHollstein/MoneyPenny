using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.App.ViewModels;

/// <summary>
/// Erster Start: Passwort festlegen. Danach: Datenbank entsperren – mit Passwort oder Windows Hello.
/// Als Sperrbildschirm (<see cref="SetLockScreen"/>) bleibt die Datenbank offen, es wird nur das Passwort geprüft.
/// </summary>
public sealed partial class LoginViewModel(IDatabaseSession database, IHelloVault hello, ILogger<LoginViewModel> log) : ObservableObject
{
    private const int MinimumPasswordLength = 8;

    public event Action? Unlocked;

    public bool IsFirstRun { get; } = !database.DatabaseExists;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Headline), nameof(Subtitle))]
    public partial bool IsLockScreen { get; private set; }

    public string Headline => IsFirstRun ? "Willkommen bei MoneyPenny" : IsLockScreen ? "MoneyPenny ist gesperrt" : "Willkommen zurück";
    public string Subtitle => IsLockScreen ? "Gesperrt nach längerer Inaktivität oder mit Windows." : "Deine Finanzen – lokal und verschlüsselt.";
    public string ActionText => IsFirstRun ? "_Datenbank anlegen" : "_Entsperren";

    /// <summary>Windows Hello ist eingerichtet – Schaltfläche zeigen und beim Öffnen automatisch anbieten.</summary>
    public bool CanUseHello => !IsFirstRun && hello.IsEnabled;

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string ConfirmPassword { get; set; } = "";

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand), nameof(UnlockWithHelloCommand))]
    public partial bool IsBusy { get; set; }

    public void SetLockScreen() => IsLockScreen = true;

    /// <summary>Beim Öffnen des Fensters: ist Hello eingerichtet, gleich den Hello-Dialog zeigen.</summary>
    public async Task StartAsync()
    {
        if (CanUseHello)
        {
            await UnlockWithHelloAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        ErrorMessage = null;
        if (IsFirstRun && !ValidateNewPassword())
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (IsFirstRun)
            {
                await database.CreateAsync(Password);
                Unlocked?.Invoke();
                return;
            }
            if (await UnlockAsync(Password) is var result && result != UnlockResult.Success)
            {
                ErrorMessage = MessageFor(result);
                Password = "";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task UnlockWithHelloAsync()
    {
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            var result = await hello.UnlockAsync();
            switch (result.Status)
            {
                case HelloUnlockStatus.Success:
                    await UnlockWithStoredPasswordAsync(result.Password!);
                    break;
                case HelloUnlockStatus.KeyMissing:
                    await DisableHelloAsync("Schlüssel fehlt");
                    break;
                case HelloUnlockStatus.Unavailable:
                    ErrorMessage = "Windows Hello ist gerade nicht verfügbar – bitte mit Passwort anmelden.";
                    break;
                case HelloUnlockStatus.Cancelled:
                    break;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Mit dem von Hello gelieferten Passwort entsperren. Nur ein falsches Passwort macht die Hinterlegung wertlos (das Passwort
    /// wurde inzwischen geändert); andere Gründe – etwa eine Datenbank, die schon eine neuere Version aktualisiert hat – lassen
    /// Hello eingerichtet und zeigen ihre eigene Meldung.
    /// </summary>
    private async Task UnlockWithStoredPasswordAsync(string password)
    {
        var result = await UnlockAsync(password);
        if (result == UnlockResult.WrongPassword)
        {
            await DisableHelloAsync("Passwort geändert");
        }
        else if (result != UnlockResult.Success)
        {
            log.LogWarning("Windows Hello: Passwort geliefert, Entsperren nicht möglich ({Result}) – Hello bleibt eingerichtet", result);
            ErrorMessage = MessageFor(result);
        }
    }

    private async Task DisableHelloAsync(string reason)
    {
        log.LogWarning("Windows Hello: hinterlegtes Passwort nicht mehr nutzbar ({Reason}) – Hello wird ausgeschaltet", reason);
        await hello.DisableAsync();
        OnPropertyChanged(nameof(CanUseHello));
        ErrorMessage = "Windows Hello ist nicht mehr eingerichtet – bitte mit Passwort anmelden und Hello in den Einstellungen neu einrichten.";
    }

    /// <summary>Entsperrt bzw. hebt die Sperre auf (dann wird nur das Passwort geprüft); meldet bei Erfolg <see cref="Unlocked"/>.</summary>
    private async Task<UnlockResult> UnlockAsync(string password)
    {
        var result = IsLockScreen
            ? await database.VerifyPasswordAsync(password) ? UnlockResult.Success : UnlockResult.WrongPassword
            : await database.UnlockAsync(password);
        if (result == UnlockResult.Success)
        {
            Unlocked?.Invoke();
        }
        return result;
    }

    private string MessageFor(UnlockResult result) => result switch
    {
        UnlockResult.DatabaseMissing => $"Die Datenbank wurde nicht gefunden: {database.DatabasePath}",
        UnlockResult.CreatedByNewerVersion =>
            "Diese Datenbank wurde schon mit einer neueren MoneyPenny-Version geöffnet. Bitte die neueste Version verwenden – "
            + "eine ältere kann sie nicht sicher lesen.",
        _ => "Das Passwort ist falsch.",
    };

    private bool CanSubmit() => !IsBusy;

    private bool ValidateNewPassword()
    {
        if (Password.Length < MinimumPasswordLength)
        {
            ErrorMessage = $"Bitte mindestens {MinimumPasswordLength} Zeichen verwenden.";
        }
        else if (Password != ConfirmPassword)
        {
            ErrorMessage = "Die beiden Passwörter stimmen nicht überein.";
        }
        return ErrorMessage is null;
    }
}
