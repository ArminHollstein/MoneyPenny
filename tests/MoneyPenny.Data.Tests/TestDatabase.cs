using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Data.Tests;

/// <summary>Frische, verschlüsselte Datenbank in einer Temp-Datei je Test.</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    public const string Password = "Test-Passwort 1";

    private readonly ServiceProvider _provider;

    private TestDatabase(string path)
    {
        Path = path;
        _provider = new ServiceCollection().AddMoneyPennyData(path).BuildServiceProvider();
    }

    public string Path { get; }
    public IDatabaseSession Session => _provider.GetRequiredService<IDatabaseSession>();
    public IUnitOfWorkFactory Factory => _provider.GetRequiredService<IUnitOfWorkFactory>();
    public IBackupService Backup => _provider.GetRequiredService<IBackupService>();

    /// <param name="path">Eigener Ort, z. B. ein eigener Ordner für Tests mit Sicherheitskopien; sonst eine Temp-Datei.</param>
    public static async Task<TestDatabase> CreateAsync(string? path = null)
    {
        var db = new TestDatabase(path ?? NewTempPath());
        await db.Session.CreateAsync(Password);
        return db;
    }

    public static string NewTempPath() =>
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"moneypenny-test-{Guid.NewGuid():N}.db");

    public async Task<int> CreateAccountAsync(string name = "Girokonto", decimal opening = 1000m,
        AccountType type = AccountType.Checking, DateOnly? openingDate = null)
    {
        var bankId = (await new BankService(Factory).GetAllAsync()).First().Id;
        return await new AccountService(Factory).SaveAsync(new AccountDraft(
            null, name, bankId, type, null, "EUR", opening, openingDate ?? new DateOnly(2026, 1, 1), null, null, null, null));
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        DeleteIfExists(Path);
    }

    public static void DeleteIfExists(string path)
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
