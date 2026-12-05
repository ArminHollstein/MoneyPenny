using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Backup einspielen: Datei und das Passwort, das beim Erstellen des Backups galt. Vorher wird geprüft, ob es passt und nicht
/// aus einer neueren Version stammt; der aktuelle Stand wird als Sicherheitskopie abgelegt. Danach startet MoneyPenny neu.
/// </summary>
public sealed partial class RestoreBackupViewModel(IBackupService backup, IDatabaseSession database, AppSettingsStore settings, DialogService dialogs)
    : EditorViewModel
{
    public override string Title => "Backup einspielen";
    public override string SaveButtonText => "_Einspielen und neu starten";
    public override bool IsDestructive => true;

    public string Explanation =>
        "Die aktuellen Daten werden durch das Backup ersetzt. Vorher legt MoneyPenny den jetzigen Stand als Sicherheitskopie im "
        + $"Datenordner ab ({Path.GetDirectoryName(database.DatabasePath)}). Ältere Backups werden automatisch auf den Stand dieser "
        + "Version gebracht; Backups aus einer neueren Version lassen sich nicht einspielen.";

    [ObservableProperty]
    public partial string? FilePath { get; set; }

    /// <summary>Das Passwort, das beim Erstellen des Backups galt – nicht unbedingt das heutige.</summary>
    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [RelayCommand]
    private void ChooseFile()
    {
        if (dialogs.AskOpenFile("Backup wählen", "MoneyPenny-Backup (*.mpbak;*.db)|*.mpbak;*.db|Alle Dateien (*.*)|*.*",
                settings.Current.LastBackupFolder) is { } path)
        {
            FilePath = path;
        }
    }

    protected override async Task SaveCoreAsync()
    {
        var path = FilePath ?? throw new DomainException("Bitte eine Backup-Datei wählen.");
        switch (await backup.RestoreAsync(path, Password))
        {
            case RestoreResult.FileMissing:
                throw new DomainException("Die Datei wurde nicht gefunden.");
            case RestoreResult.WrongPassword:
                throw new DomainException("Das Backup lässt sich mit diesem Passwort nicht öffnen. Es braucht das Passwort, das beim Erstellen galt.");
            case RestoreResult.CreatedByNewerVersion:
                throw new DomainException("Dieses Backup stammt aus einer neueren MoneyPenny-Version. Bitte zuerst MoneyPenny aktualisieren.");
        }
    }
}
