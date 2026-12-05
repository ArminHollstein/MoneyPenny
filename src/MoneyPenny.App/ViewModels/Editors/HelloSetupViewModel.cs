using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Windows Hello einrichten: einmal das Passwort bestätigen, dann den Hello-Dialog von Windows.</summary>
public sealed partial class HelloSetupViewModel(IDatabaseSession database, WindowsHelloVault hello) : EditorViewModel
{
    public override string Title => "Windows Hello einrichten";
    public override string SaveButtonText => "_Weiter mit Windows Hello";

    public string Explanation =>
        "Bestätige einmal dein MoneyPenny-Passwort. Danach fragt Windows nach PIN, Fingerabdruck oder Gesicht. "
        + "Ab dem nächsten Start reicht das zum Entsperren – das Passwort bleibt als Rückfallweg.";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    protected override async Task SaveCoreAsync()
    {
        if (!await database.VerifyPasswordAsync(Password))
        {
            throw new DomainException("Das Passwort ist falsch.");
        }
        if (!await hello.EnableAsync(Password))
        {
            throw new DomainException("Windows Hello wurde abgebrochen – es wurde nichts eingerichtet.");
        }
    }
}
