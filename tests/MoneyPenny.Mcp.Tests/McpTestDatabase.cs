using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Data;
using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>
/// Echte, verschlüsselte Datenbank in einem Temp-Ordner (mit den Standardkategorien) für Werkzeug-Tests. Geschrieben wird
/// über <see cref="Writer"/>; <see cref="CreateAccess"/> liefert den Zugang, wie ihn der Server hat: Hello als Fake, die
/// Datenbank erst beim ersten Aufruf und nur lesend geöffnet.
/// </summary>
internal sealed class McpTestDatabase : IAsyncDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"moneypenny-mcp-db-{Guid.NewGuid():N}")).FullName;
    private readonly List<ServiceProvider> _providers = [];

    private McpTestDatabase()
    {
    }

    public string DatabasePath => Path.Combine(_folder, "moneypenny.db");

    /// <summary>Dienste mit Schreibzugriff, nur zum Anlegen der Testdaten.</summary>
    public ServiceProvider Writer { get; private set; } = null!;

    public static async Task<McpTestDatabase> CreateAsync()
    {
        var database = new McpTestDatabase();
        database.Writer = database.NewProvider();
        await database.Writer.GetRequiredService<IDatabaseSession>().CreateAsync(FakeHelloVault.TestPassword);
        return database;
    }

    /// <summary>Eigene Dienste und eigener Zugang wie im Server; die Dienste sind erst nach dem ersten Aufruf nutzbar.</summary>
    public (DatabaseAccess Access, ServiceProvider Services) CreateAccess(FakeHelloVault? hello = null)
    {
        var provider = NewProvider();
        var access = new DatabaseAccess(
            hello ?? new FakeHelloVault(),
            provider.GetRequiredService<IReadOnlyDatabaseSession>(),
            provider.GetRequiredService<DatabaseOptions>(),
            new ListLogger<DatabaseAccess>());
        return (access, provider);
    }

    /// <summary>Wie <see cref="CreateAccess"/>, zusätzlich mit den Vertragsnummern für die Maskierung – wie im Server.</summary>
    public (DatabaseAccess Access, ServiceProvider Services, KnownContractNumbers Contracts) CreateMaskedAccess()
    {
        var provider = NewProvider();
        var contracts = new KnownContractNumbers(provider.GetRequiredService<AccountService>());
        var access = new DatabaseAccess(
            new FakeHelloVault(),
            provider.GetRequiredService<IReadOnlyDatabaseSession>(),
            provider.GetRequiredService<DatabaseOptions>(),
            new ListLogger<DatabaseAccess>(),
            contracts);
        return (access, provider, contracts);
    }

    public ValueTask DisposeAsync()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
        return ValueTask.CompletedTask;
    }

    private ServiceProvider NewProvider()
    {
        var provider = new ServiceCollection().AddMoneyPennyData(DatabasePath).AddMoneyPennyApplication().BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }
}
