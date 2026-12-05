namespace MoneyPenny.Platform.Security;

/// <summary>Das Entsperren per Windows Hello – als Schnittstelle, damit der Ablauf ohne echtes Hello testbar ist.</summary>
public interface IHelloVault
{
    /// <summary>Ist für die Datenbank ein Passwort hinterlegt?</summary>
    bool IsEnabled { get; }

    /// <summary>Ist auf diesem PC Windows Hello (PIN, Fingerabdruck oder Gesicht) eingerichtet?</summary>
    Task<bool> IsHelloSupportedAsync();

    /// <summary>Zeigt den Hello-Dialog und liefert nach Bestätigung das hinterlegte Passwort.</summary>
    Task<HelloUnlockResult> UnlockAsync();

    /// <summary>Entfernt das hinterlegte Passwort und den Hello-Schlüssel – nur, wenn die Hinterlegung wirklich wertlos ist.</summary>
    Task DisableAsync();
}
