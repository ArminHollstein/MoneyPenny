using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Data.Repositories;

namespace MoneyPenny.Data;

public static class DataServiceCollectionExtensions
{
    public static IServiceCollection AddMoneyPennyData(this IServiceCollection services, string databasePath)
    {
        services.AddSingleton(new DatabaseOptions { DatabasePath = databasePath });
        services.AddSingleton<DatabaseSession>();
        services.AddSingleton<IDatabaseSession>(sp => sp.GetRequiredService<DatabaseSession>());
        services.AddSingleton<IReadOnlyDatabaseSession>(sp => sp.GetRequiredService<DatabaseSession>());
        services.AddSingleton<IUnitOfWorkFactory, UnitOfWorkFactory>();
        services.AddSingleton<IBackupService, BackupService>();
        return services;
    }
}

/// <summary>Nur für <c>dotnet ef migrations</c>; zur Laufzeit erzeugt <see cref="DatabaseSession"/> die Contexts.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MoneyPennyDbContext>
{
    public MoneyPennyDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<MoneyPennyDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
