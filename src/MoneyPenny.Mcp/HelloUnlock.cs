using System.Runtime.InteropServices;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.Mcp;

/// <summary>Ergebnis des Entsperrens: entweder das Passwort oder eine Meldung für den Nutzer, nie beides.</summary>
internal sealed record HelloUnlockOutcome(string? Password, string? Error)
{
    public static HelloUnlockOutcome Failed(string error) => new(null, error);
}

internal static class HelloUnlock
{
    // Ohne Pfad: Die Meldung geht über das Protokoll an das Modell, der Pfad enthält den Windows-Benutzernamen.
    public const string DatabaseNotFound = "Datenbank nicht gefunden. Pfad prüfen (--db in der MCP-Konfiguration, sonst der Standardordner von MoneyPenny).";

    public const string SetupHint = "in MoneyPenny unter Einstellungen › Sicherheit";

    /// <summary>Entsperrt per Windows Hello. Das Passwort wird nie in eine Meldung übernommen.</summary>
    public static async Task<HelloUnlockOutcome> RunAsync(IHelloVault hello, string databasePath)
    {
        if (!File.Exists(databasePath))
        {
            return HelloUnlockOutcome.Failed(DatabaseNotFound);
        }
        if (!await hello.IsHelloSupportedAsync())
        {
            return HelloUnlockOutcome.Failed("Windows Hello ist auf diesem PC nicht eingerichtet (PIN, Fingerabdruck oder Gesicht in den Windows-Einstellungen).");
        }
        if (!hello.IsEnabled)
        {
            return HelloUnlockOutcome.Failed($"Windows Hello ist für diese Datenbank nicht eingerichtet: {SetupHint} einrichten.");
        }

        HelloUnlockResult result;
        try
        {
            result = await hello.UnlockAsync();
        }
        catch (COMException e)
        {
            // WinRT meldet z. B. eine per Richtlinie gesperrte Hello-Nutzung als Ausnahme statt als Status.
            return HelloUnlockOutcome.Failed($"Windows Hello ist gerade nicht nutzbar (0x{e.HResult:X8}).");
        }

        return result.Status switch
        {
            HelloUnlockStatus.Success => new(result.Password, null),
            HelloUnlockStatus.Cancelled => HelloUnlockOutcome.Failed("Windows Hello wurde abgebrochen. Beim nächsten Aufruf wird erneut gefragt."),
            HelloUnlockStatus.Unavailable => HelloUnlockOutcome.Failed("Windows Hello ist gerade nicht nutzbar."),
            _ => HelloUnlockOutcome.Failed($"Der Windows-Hello-Schlüssel fehlt oder wurde ersetzt: {SetupHint} neu einrichten."),
        };
    }
}
