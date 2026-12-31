using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Data.Seeding;

namespace MoneyPenny.Data;

public sealed class DatabaseOptions
{
    public required string DatabasePath { get; init; }
}

/// <summary>
/// Hält das Passwort der verschlüsselten Datenbank (SQLite3 Multiple Ciphers) für die Dauer der Sitzung
/// und erzeugt daraus die DbContexts.
/// </summary>
public sealed class DatabaseSession : IDatabaseSession, IReadOnlyDatabaseSession
{
    private const int SqliteNotADatabase = 26;

    private string? _password;

    /// <summary>Über <see cref="OpenReadOnlyAsync"/> geöffnet: alle Verbindungen nur lesend.</summary>
    private bool _readOnly;

    private enum SchemaState
    {
        Current,
        CreatedByNewerVersion,
        RequiresUpdate,
    }

    static DatabaseSession() => SQLitePCL.Batteries_V2.Init();

    public DatabaseSession(DatabaseOptions options)
    {
        DatabasePath = options.DatabasePath;
    }

    public string DatabasePath { get; }
    public bool DatabaseExists => File.Exists(DatabasePath);
    public bool IsUnlocked => _password is not null;

    public async Task CreateAsync(string password, CancellationToken ct = default)
    {
        if (DatabaseExists)
        {
            throw new InvalidOperationException($"Die Datenbank {DatabasePath} existiert bereits.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        _password = password;
        await InitializeAsync(copyBeforeMigration: false, ct);
    }

    public async Task<UnlockResult> UnlockAsync(string password, CancellationToken ct = default)
    {
        if (!DatabaseExists)
        {
            return UnlockResult.DatabaseMissing;
        }
        if (!await CanOpenAsync(DatabasePath, password, ct))
        {
            return UnlockResult.WrongPassword;
        }
        if (await ReadSchemaStateAsync(DatabasePath, password, readOnly: false, ct) == SchemaState.CreatedByNewerVersion)
        {
            return UnlockResult.CreatedByNewerVersion;
        }

        _password = password;
        await InitializeAsync(copyBeforeMigration: true, ct);
        return UnlockResult.Success;
    }

    public async Task<UnlockResult> OpenReadOnlyAsync(string password, CancellationToken ct = default)
    {
        if (!DatabaseExists)
        {
            return UnlockResult.DatabaseMissing;
        }
        if (!await CanOpenAsync(DatabasePath, password, ct, readOnly: true))
        {
            return UnlockResult.WrongPassword;
        }
        switch (await ReadSchemaStateAsync(DatabasePath, password, readOnly: true, ct))
        {
            case SchemaState.CreatedByNewerVersion:
                return UnlockResult.CreatedByNewerVersion;
            case SchemaState.RequiresUpdate:
                return UnlockResult.RequiresUpdate;
        }

        _password = password;
        _readOnly = true;
        return UnlockResult.Success;
    }

    public Task<bool> VerifyPasswordAsync(string password, CancellationToken ct = default) =>
        DatabaseExists ? CanOpenAsync(DatabasePath, password, ct) : Task.FromResult(false);

    /// <summary>Datei des zuletzt vor einem Update gesicherten Stands – für den Hinweis nach einer Datenbankänderung.</summary>
    public string? LastUpdateCopy { get; private set; }

    public string? LastRestoreCopy { get; private set; }

    public int ResplitReceiptBookings { get; private set; }

    internal async Task<RestoreResult> RestoreAsync(string backupPath, string password, CancellationToken ct)
    {
        if (!File.Exists(backupPath))
        {
            return RestoreResult.FileMissing;
        }
        if (!await CanOpenAsync(backupPath, password, ct))
        {
            return RestoreResult.WrongPassword;
        }
        if (await ReadSchemaStateAsync(backupPath, password, readOnly: false, ct) == SchemaState.CreatedByNewerVersion)
        {
            return RestoreResult.CreatedByNewerVersion;
        }

        if (IsUnlocked && DatabaseExists)
        {
            LastRestoreCopy = await Task.Run(() => SafetyCopies.Create(ConnectionString, DatabasePath, SafetyCopies.BeforeRestore), ct);
        }
        SqliteConnection.ClearAllPools();
        foreach (var sidecar in new[] { "-wal", "-shm", "-journal" })
        {
            // Reste eines Journals der alten Datei dürfen nicht auf das Backup angewendet werden.
            File.Delete(DatabasePath + sidecar);
        }
        File.Copy(backupPath, DatabasePath, overwrite: true);

        _password = password;
        await InitializeAsync(copyBeforeMigration: false, ct);
        return RestoreResult.Success;
    }

    public async Task<bool> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        if (currentPassword != _password || !await CanOpenAsync(DatabasePath, currentPassword, ct))
        {
            return false;
        }

        await using (var connection = new SqliteConnection(BuildConnectionString(DatabasePath, currentPassword, pooling: false)))
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA rekey = {QuoteLiteral(newPassword)};";
            await command.ExecuteNonQueryAsync(ct);
        }

        SqliteConnection.ClearAllPools();
        _password = newPassword;
        return true;
    }

    internal string ConnectionString =>
        BuildConnectionString(DatabasePath, _password ?? throw new InvalidOperationException("Die Datenbank ist noch gesperrt."), readOnly: _readOnly);

    internal MoneyPennyDbContext CreateContext() => new(
        new DbContextOptionsBuilder<MoneyPennyDbContext>().UseSqlite(ConnectionString).Options);

    internal static string BuildConnectionString(string path, string password, bool pooling = true, bool readOnly = false) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Password = password,
            ForeignKeys = true,
            Pooling = pooling,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
        }.ToString();

    /// <param name="copyBeforeMigration">Bringt ein Update Datenbankänderungen mit, vorher den alten Stand sichern.</param>
    private async Task InitializeAsync(bool copyBeforeMigration, CancellationToken ct)
    {
        // Nur auf den Schreibwegen (Anlegen, Entsperren, Wiederherstellen) – das schreibgeschützte Öffnen fasst keine Datei an.
        SafetyCopies.RenameLegacyCopies(DatabasePath);
        await using var db = CreateContext();
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (copyBeforeMigration && pending.Count > 0)
        {
            LastUpdateCopy = await Task.Run(() => SafetyCopies.Create(ConnectionString, DatabasePath, SafetyCopies.BeforeUpdate), ct);
        }
        await db.Database.MigrateAsync(ct);
        await DataSeeder.SeedAsync(db, ct);
        if (pending.Any(m => m.EndsWith("_" + ReceiptBookingResplit.Migration, StringComparison.Ordinal)))
        {
            ResplitReceiptBookings = await ReceiptBookingResplit.RunAsync(db, ct);
        }
    }

    /// <summary>
    /// Vergleicht die eingespielten Datenbankänderungen mit denen dieser Version: unbekannte stammen aus einer neueren
    /// Version, fehlende müsste erst eine Migration nachholen.
    /// </summary>
    private static async Task<SchemaState> ReadSchemaStateAsync(string path, string password, bool readOnly, CancellationToken ct)
    {
        await using var db = new MoneyPennyDbContext(
            new DbContextOptionsBuilder<MoneyPennyDbContext>().UseSqlite(BuildConnectionString(path, password, pooling: false, readOnly)).Options);
        var known = db.Database.GetMigrations().ToHashSet();
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToHashSet();
        if (applied.Any(m => !known.Contains(m)))
        {
            return SchemaState.CreatedByNewerVersion;
        }
        return known.All(applied.Contains) ? SchemaState.Current : SchemaState.RequiresUpdate;
    }

    private static async Task<bool> CanOpenAsync(string path, string password, CancellationToken ct, bool readOnly = false)
    {
        try
        {
            await using var connection = new SqliteConnection(BuildConnectionString(path, password, pooling: false, readOnly));
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM sqlite_master;";
            await command.ExecuteScalarAsync(ct);
            return true;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == SqliteNotADatabase)
        {
            return false;
        }
    }

    private static string QuoteLiteral(string value) => $"'{value.Replace("'", "''")}'";
}
