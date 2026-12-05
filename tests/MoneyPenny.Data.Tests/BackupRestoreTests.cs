using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;

namespace MoneyPenny.Data.Tests;

/// <summary>Jeder Test in einem eigenen Ordner – Sicherheitskopien liegen neben der Datenbank und werden je Ordner gezählt.</summary>
public sealed class BackupRestoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"moneypenny-backup-test-{Guid.NewGuid():N}")).FullName;

    private string DatabasePath => Path.Combine(_folder, "moneypenny.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    private static async Task<IReadOnlyList<string>> AccountNamesAsync(TestDatabase db) =>
        (await new AccountService(db.Factory).GetAllAsync(includeArchived: true)).Select(a => a.Name).Order().ToList();

    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Password = TestDatabase.Password, Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private string[] CopiesFor(string occasion) => Directory.GetFiles(_folder, $"MoneyPenny-Backup-*-{occasion}*.mpbak");

    [Fact]
    public async Task Restore_ReplacesData_AndKeepsSafetyCopyOfCurrentState()
    {
        await using var db = await TestDatabase.CreateAsync(DatabasePath);
        await db.CreateAccountAsync("Vorher");
        var backupPath = Path.Combine(_folder, "MoneyPenny-Backup-2026-11-20_0035.mpbak");
        await db.Backup.CreateBackupAsync(backupPath);
        await db.CreateAccountAsync("Nachher");

        Assert.Equal(RestoreResult.Success, await db.Backup.RestoreAsync(backupPath, TestDatabase.Password));

        Assert.Equal(["Vorher"], await AccountNamesAsync(db));
        var copy = Assert.Single(CopiesFor("vor-Wiederherstellung"));
        Assert.Equal(copy, db.Session.LastRestoreCopy);
    }

    [Fact]
    public async Task Restore_RejectsWrongPasswordAndMissingFile_WithoutTouchingData()
    {
        await using var db = await TestDatabase.CreateAsync(DatabasePath);
        await db.CreateAccountAsync("Bleibt");
        var backupPath = Path.Combine(_folder, "backup.mpbak");
        await db.Backup.CreateBackupAsync(backupPath);

        Assert.Equal(RestoreResult.WrongPassword, await db.Backup.RestoreAsync(backupPath, "falsch"));
        Assert.Equal(RestoreResult.FileMissing, await db.Backup.RestoreAsync(backupPath + ".fehlt", TestDatabase.Password));
        Assert.Equal(["Bleibt"], await AccountNamesAsync(db));
        Assert.Empty(CopiesFor("vor-Wiederherstellung"));
    }

    [Fact]
    public async Task DatabaseFromNewerVersion_IsNeitherOpenedNorRestored()
    {
        await using var db = await TestDatabase.CreateAsync(DatabasePath);
        var newerPath = Path.Combine(_folder, "neuer.db");
        await db.Backup.CreateBackupAsync(newerPath);
        Execute(newerPath, "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('29991231000000_Zukunft', '99.0.0');");

        await using var provider = new ServiceCollection().AddMoneyPennyData(newerPath).BuildServiceProvider();

        Assert.Equal(UnlockResult.CreatedByNewerVersion, await provider.GetRequiredService<IDatabaseSession>().UnlockAsync(TestDatabase.Password));
        Assert.Equal(RestoreResult.CreatedByNewerVersion, await db.Backup.RestoreAsync(newerPath, TestDatabase.Password));
    }

    [Fact]
    public async Task Unlock_WithPendingMigration_SavesPreviousStateFirst()
    {
        var olderPath = Path.Combine(_folder, "aelter.db");
        await using (var db = await TestDatabase.CreateAsync(DatabasePath))
        {
            await db.Backup.CreateBackupAsync(olderPath);
        }
        // Stand vor der letzten Datenbankänderung herstellen: Spalte entfernen und Migration als nicht eingespielt markieren.
        Execute(olderPath, "ALTER TABLE Transactions DROP COLUMN ModifiedAt;");
        Execute(olderPath, "DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_TransactionModifiedAt';");

        await using var provider = new ServiceCollection().AddMoneyPennyData(olderPath).BuildServiceProvider();
        var session = provider.GetRequiredService<IDatabaseSession>();

        Assert.Equal(UnlockResult.Success, await session.UnlockAsync(TestDatabase.Password));
        var copy = Assert.Single(CopiesFor("vor-Update"));
        Assert.Equal(copy, session.LastUpdateCopy);
        Assert.Matches(@"MoneyPenny-Backup-\d{4}-\d{2}-\d{2}_\d{4}-vor-Update\.mpbak$", copy);
    }

    [Fact]
    public async Task CopiesFromOlderVersion_AreRenamedToTheCommonScheme()
    {
        File.WriteAllText(Path.Combine(_folder, "moneypenny-vor-update-2026-11-20_093613.db"), "x");
        File.WriteAllText(Path.Combine(_folder, "moneypenny-vor-wiederherstellung-2026-11-19_101500.db"), "x");

        await using var provider = new ServiceCollection().AddMoneyPennyData(DatabasePath).BuildServiceProvider();
        await provider.GetRequiredService<IDatabaseSession>().CreateAsync(TestDatabase.Password);

        Assert.Equal(
            ["MoneyPenny-Backup-2026-11-19_1015-vor-Wiederherstellung.mpbak", "MoneyPenny-Backup-2026-11-20_0936-vor-Update.mpbak"],
            Directory.GetFiles(_folder, "*.mpbak").Select(Path.GetFileName).Order());
        Assert.Empty(Directory.GetFiles(_folder, "moneypenny-vor-*"));
    }
}
