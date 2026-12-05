using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Data.Tests;

/// <summary>Schreibgeschütztes Öffnen für den MCP-Server. Jeder Test in einem eigenen Ordner.</summary>
public sealed class ReadOnlySessionTests : IDisposable
{
    private const int SqliteReadOnly = 8;

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"moneypenny-readonly-test-{Guid.NewGuid():N}")).FullName;

    private string DatabasePath => Path.Combine(_folder, "moneypenny.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    private static ServiceProvider NewProvider(string path) => new ServiceCollection().AddMoneyPennyData(path).BuildServiceProvider();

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

    private static long Scalar(string path, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Password = TestDatabase.Password, Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    private async Task<TestDatabase> CreateDatabaseWithAccountAsync(string account)
    {
        var db = await TestDatabase.CreateAsync(DatabasePath);
        await db.CreateAccountAsync(account);
        return db;
    }

    [Fact]
    public async Task OpenReadOnly_WithCorrectPassword_ReadsData()
    {
        await using var db = await CreateDatabaseWithAccountAsync("Girokonto");
        await using var provider = NewProvider(DatabasePath);

        Assert.Equal(UnlockResult.Success, await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password));

        var accounts = await new AccountService(provider.GetRequiredService<IUnitOfWorkFactory>()).GetAllAsync(includeArchived: true);
        Assert.Equal(["Girokonto"], accounts.Select(a => a.Name));
    }

    [Fact]
    public async Task OpenReadOnly_RejectsWrongPasswordAndMissingFile()
    {
        await using var db = await CreateDatabaseWithAccountAsync("Girokonto");
        await using var provider = NewProvider(DatabasePath);
        await using var missing = NewProvider(Path.Combine(_folder, "fehlt.db"));

        Assert.Equal(UnlockResult.WrongPassword, await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync("falsch"));
        Assert.Equal(UnlockResult.DatabaseMissing, await missing.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password));
        Assert.False(provider.GetRequiredService<IDatabaseSession>().IsUnlocked);
    }

    [Fact]
    public async Task OpenReadOnly_DatabaseFromNewerVersion_IsRejected()
    {
        await using var db = await CreateDatabaseWithAccountAsync("Girokonto");
        Execute(DatabasePath, "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('29991231000000_Zukunft', '99.0.0');");
        await using var provider = NewProvider(DatabasePath);

        Assert.Equal(UnlockResult.CreatedByNewerVersion, await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password));
        Assert.False(provider.GetRequiredService<IDatabaseSession>().IsUnlocked);
    }

    [Fact]
    public async Task OpenReadOnly_DatabaseFromOlderVersion_RequiresUpdate_WithoutMigratingOrCopying()
    {
        await using var db = await CreateDatabaseWithAccountAsync("Girokonto");
        Execute(DatabasePath, "ALTER TABLE Transactions DROP COLUMN ModifiedAt;");
        Execute(DatabasePath, "DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_TransactionModifiedAt';");
        await using var provider = NewProvider(DatabasePath);

        Assert.Equal(UnlockResult.RequiresUpdate, await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password));

        Assert.False(provider.GetRequiredService<IDatabaseSession>().IsUnlocked);
        Assert.Empty(Directory.GetFiles(_folder, "*.mpbak"));
        Assert.Equal(0, Scalar(DatabasePath, "SELECT count(*) FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_TransactionModifiedAt';"));
    }

    [Fact]
    public async Task OpenReadOnly_WriteAttempt_FailsAndChangesNothing()
    {
        await using var db = await CreateDatabaseWithAccountAsync("Girokonto");
        await using var provider = NewProvider(DatabasePath);
        await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password);
        var factory = provider.GetRequiredService<IUnitOfWorkFactory>();
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var draft = new AccountDraft(null, "Neu", bankId, AccountType.Checking, null, "EUR", 0m, new DateOnly(2026, 1, 1), null, null, null, null);

        var error = await Record.ExceptionAsync(() => new AccountService(factory).SaveAsync(draft));

        Assert.NotNull(error);
        Assert.Equal(SqliteReadOnly, InnerSqliteException(error)?.SqliteErrorCode);
        Assert.Equal(1, Scalar(DatabasePath, "SELECT count(*) FROM Accounts;"));
    }

    /// <summary>Die Datenbank läuft im WAL-Modus: Ist die App zu, fehlen -wal und -shm, der lesende Zugriff muss sie selbst anlegen können.</summary>
    [Fact]
    public async Task OpenReadOnly_WorksWhenNoOtherConnectionIsOpen()
    {
        await using (var writer = NewProvider(DatabasePath))
        {
            await writer.GetRequiredService<IDatabaseSession>().CreateAsync(TestDatabase.Password);
        }
        SqliteConnection.ClearAllPools();
        await using var provider = NewProvider(DatabasePath);

        Assert.Equal(UnlockResult.Success, await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password));

        Assert.NotEmpty(await new BankService(provider.GetRequiredService<IUnitOfWorkFactory>()).GetAllAsync());
    }

    [Fact]
    public async Task OpenReadOnly_DoesNotRenameLegacyCopies()
    {
        await using var db = await CreateDatabaseWithAccountAsync("Girokonto");
        var legacy = Path.Combine(_folder, "moneypenny-vor-update-2026-11-20_093613.db");
        File.WriteAllText(legacy, "x");
        await using var provider = NewProvider(DatabasePath);

        await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password);

        Assert.True(File.Exists(legacy));
        Assert.Empty(Directory.GetFiles(_folder, "*.mpbak"));
    }

    [Fact]
    public async Task OpenReadOnly_SeesChangesOfAWriterRunningInParallel()
    {
        await using var writer = await TestDatabase.CreateAsync(DatabasePath);
        await writer.CreateAccountAsync("Erstes");
        await using var provider = NewProvider(DatabasePath);
        await provider.GetRequiredService<IReadOnlyDatabaseSession>().OpenReadOnlyAsync(TestDatabase.Password);
        var accounts = new AccountService(provider.GetRequiredService<IUnitOfWorkFactory>());

        await writer.CreateAccountAsync("Zweites");

        Assert.Equal(["Erstes", "Zweites"], (await accounts.GetAllAsync(includeArchived: true)).Select(a => a.Name).Order());
    }

    private static SqliteException? InnerSqliteException(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is SqliteException sqlite)
            {
                return sqlite;
            }
        }
        return null;
    }
}
