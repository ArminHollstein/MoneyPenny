namespace MoneyPenny.Application.Abstractions;

public enum UnlockResult
{
    Success,
    WrongPassword,
    DatabaseMissing,

    /// <summary>Die Datenbank wurde schon mit einer neueren MoneyPenny-Version geändert – diese Version kennt ihr Schema nicht.</summary>
    CreatedByNewerVersion,

    /// <summary>
    /// Die Datenbank ist älter als diese Version und müsste erst aktualisiert werden. Nur beim schreibgeschützten Öffnen –
    /// die App aktualisiert sie beim normalen Entsperren selbst.
    /// </summary>
    RequiresUpdate,
}

public enum RestoreResult
{
    Success,
    FileMissing,
    WrongPassword,

    /// <summary>Das Backup stammt aus einer neueren MoneyPenny-Version und lässt sich hier nicht öffnen.</summary>
    CreatedByNewerVersion,
}

/// <summary>Zugang zur verschlüsselten Datenbank: Anlegen, Entsperren, Passwort ändern.</summary>
public interface IDatabaseSession
{
    string DatabasePath { get; }
    bool DatabaseExists { get; }
    bool IsUnlocked { get; }

    /// <summary>Sicherheitskopie, die beim Entsperren vor einer Datenbankänderung durch ein Update angelegt wurde.</summary>
    string? LastUpdateCopy { get; }

    /// <summary>Sicherheitskopie des Stands vor dem zuletzt eingespielten Backup.</summary>
    string? LastRestoreCopy { get; }

    /// <summary>Buchungen mit Kassenbon, die beim Entsperren auf eine Zeile je Bon-Position umgestellt wurden.</summary>
    int ResplitReceiptBookings { get; }

    Task CreateAsync(string password, CancellationToken ct = default);
    Task<UnlockResult> UnlockAsync(string password, CancellationToken ct = default);
    Task<bool> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default);

    /// <summary>Prüft das Passwort, ohne die Sitzung zu ändern – z. B. zum Aufheben der automatischen Sperre.</summary>
    Task<bool> VerifyPasswordAsync(string password, CancellationToken ct = default);
}

/// <summary>
/// Zugang nur zum Lesen, z. B. für den MCP-Server: keine Migration, kein Seeding, keine Sicherheitskopie und keine
/// Schreibverbindung. Eine Datenbank, die nicht zur Version passt, wird abgelehnt statt angepasst.
/// </summary>
public interface IReadOnlyDatabaseSession
{
    Task<UnlockResult> OpenReadOnlyAsync(string password, CancellationToken ct = default);
}

public interface IBackupService
{
    /// <summary>Erstellt eine konsistente, ebenfalls verschlüsselte Kopie der Datenbank.</summary>
    Task CreateBackupAsync(string targetPath, CancellationToken ct = default);

    /// <summary>
    /// Ersetzt die Datenbank durch ein Backup (mit dessen Passwort). Vorher wird geprüft, ob es sich öffnen lässt und nicht
    /// aus einer neueren Version stammt, und der aktuelle Stand als Sicherheitskopie abgelegt. Ältere Backups werden danach
    /// auf den aktuellen Stand gebracht.
    /// </summary>
    Task<RestoreResult> RestoreAsync(string backupPath, string password, CancellationToken ct = default);
}
