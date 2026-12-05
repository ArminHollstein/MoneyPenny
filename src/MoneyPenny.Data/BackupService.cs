using MoneyPenny.Application.Abstractions;

namespace MoneyPenny.Data;

/// <summary>Sichert die Datenbank über die SQLite-Backup-API und spielt Backups wieder ein; Kopien sind mit demselben Passwort verschlüsselt.</summary>
internal sealed class BackupService(DatabaseSession session) : IBackupService
{
    public async Task CreateBackupAsync(string targetPath, CancellationToken ct = default)
    {
        if (Path.GetFullPath(targetPath).Equals(Path.GetFullPath(session.DatabasePath), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Das Backup kann nicht die Datenbank selbst überschreiben.");
        }
        await Task.Run(() => SafetyCopies.Copy(session.ConnectionString, targetPath), ct);
    }

    public Task<RestoreResult> RestoreAsync(string backupPath, string password, CancellationToken ct = default) =>
        session.RestoreAsync(backupPath, password, ct);
}
