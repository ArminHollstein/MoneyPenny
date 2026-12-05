using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;

namespace MoneyPenny.Data.Tests;

public class DatabaseSessionTests
{
    private static IDatabaseSession NewSession(string path) =>
        new ServiceCollection().AddMoneyPennyData(path).BuildServiceProvider().GetRequiredService<IDatabaseSession>();

    [Fact]
    public async Task Create_SeedsCategoriesAndIngBank()
    {
        await using var db = await TestDatabase.CreateAsync();

        var hierarchy = await new CategoryService(db.Factory).GetHierarchyAsync();
        var banks = await new BankService(db.Factory).GetAllAsync();

        Assert.Contains(hierarchy.All, c => c.Name == "Strom" && c.IsFixedCost);
        Assert.Contains(hierarchy.All, c => c.SystemKey == Domain.Categories.SystemCategoryKey.Dividends);
        Assert.Equal("ING", Assert.Single(banks).Name);
    }

    [Fact]
    public async Task Unlock_WithWrongPassword_Fails_WithCorrectPassword_Succeeds()
    {
        await using var db = await TestDatabase.CreateAsync();
        SqliteConnection.ClearAllPools();

        Assert.Equal(UnlockResult.WrongPassword, await NewSession(db.Path).UnlockAsync("falsch"));
        Assert.Equal(UnlockResult.Success, await NewSession(db.Path).UnlockAsync(TestDatabase.Password));
    }

    [Fact]
    public async Task Unlock_MissingDatabase_ReportsMissing()
    {
        Assert.Equal(UnlockResult.DatabaseMissing, await NewSession(TestDatabase.NewTempPath()).UnlockAsync("x"));
    }

    [Fact]
    public async Task DatabaseFile_IsNotReadableWithoutPassword()
    {
        await using var db = await TestDatabase.CreateAsync();
        SqliteConnection.ClearAllPools();

        var header = new byte[16];
        await using (var stream = File.OpenRead(db.Path))
        {
            await stream.ReadExactlyAsync(header);
        }
        Assert.NotEqual("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(header));

        Assert.Throws<SqliteException>(() =>
        {
            using var connection = new SqliteConnection($"Data Source={db.Path};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM Accounts";
            command.ExecuteScalar();
        });
    }

    [Fact]
    public async Task ChangePassword_RequiresCurrentPassword_AndReencrypts()
    {
        await using var db = await TestDatabase.CreateAsync();

        Assert.False(await db.Session.ChangePasswordAsync("falsch", "neu-neu-neu"));
        Assert.True(await db.Session.ChangePasswordAsync(TestDatabase.Password, "neu-neu-neu"));
        await db.CreateAccountAsync();

        Assert.Equal(UnlockResult.WrongPassword, await NewSession(db.Path).UnlockAsync(TestDatabase.Password));
        Assert.Equal(UnlockResult.Success, await NewSession(db.Path).UnlockAsync("neu-neu-neu"));
    }

    [Fact]
    public async Task Backup_IsEncryptedWithSamePasswordAndContainsData()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.CreateAccountAsync("Backup-Konto");
        var backupPath = TestDatabase.NewTempPath();
        try
        {
            await db.Backup.CreateBackupAsync(backupPath);

            Assert.Equal(UnlockResult.WrongPassword, await NewSession(backupPath).UnlockAsync("falsch"));
            var services = new ServiceCollection().AddMoneyPennyData(backupPath).BuildServiceProvider();
            Assert.Equal(UnlockResult.Success, await services.GetRequiredService<IDatabaseSession>().UnlockAsync(TestDatabase.Password));
            var accounts = await new AccountService(services.GetRequiredService<IUnitOfWorkFactory>()).GetSummariesAsync(true);
            Assert.Equal("Backup-Konto", Assert.Single(accounts).Account.Name);
        }
        finally
        {
            TestDatabase.DeleteIfExists(backupPath);
        }
    }
}
