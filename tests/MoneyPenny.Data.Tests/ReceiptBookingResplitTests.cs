using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Umstellung des Bestands: Buchungen mit Kassenbon, noch je Kategorie aufgeteilt, bekommen eine Zeile je Position.</summary>
public sealed class ReceiptBookingResplitTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 11, 28);

    /// <summary>Eigener Ordner: Das Entsperren mit offener Migration legt daneben eine Sicherung „vor Update“ an.</summary>
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"moneypenny-resplit-{Guid.NewGuid():N}")).FullName;

    private string DatabasePath => Path.Combine(_folder, "moneypenny.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Unlock_WithPendingMarkerMigration_SplitsOldReceiptBookingsPerPosition()
    {
        await using var db = await TestDatabase.CreateAsync(DatabasePath);
        var all = (await new CategoryService(db.Factory).GetHierarchyAsync()).All;
        var (food, drugstore) = (all.First(c => c.Name == "Lebensmittel").Id, all.First(c => c.Name == "Drogerie").Id);
        var account = await db.CreateAccountAsync();
        var id = await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, account, Day, null, -6.52m, "Musterladen", null,
            "Einkauf", null, null, [new SplitLine(-6.52m, null)], [], ApplyRules: false));

        await using (var uow = db.Factory.Create())
        {
            var milk = Article.Create("Milch", "MUSTERLADEN", food);
            var soap = Article.Create("Seife", "MUSTERLADEN", drugstore);
            var bananas = Article.Create("Bananen", "MUSTERLADEN", food);
            foreach (var article in new[] { milk, soap, bananas })
            {
                uow.Receipts.AddArticle(article);
            }
            var receipt = Receipt.Create("Musterladen", Day, 6.52m);
            receipt.TransactionId = id;
            receipt.AddItem("MILCH", 1.09m, milk);
            receipt.AddItem("SEIFE", 2.95m, soap);
            receipt.AddItem("BANANEN", 2.48m, bananas);
            uow.Receipts.Add(receipt);
            var transaction = (await uow.Transactions.FindAsync(id))!;
            transaction.SetAmountAndSplits(-6.52m, [new SplitLine(-3.57m, food), new SplitLine(-2.95m, drugstore)]);
            await uow.SaveChangesAsync();
        }
        Execute(db.Path, "DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_SplitReceiptBookingsPerPosition';");

        await using var provider = new ServiceCollection().AddMoneyPennyData(db.Path).BuildServiceProvider();
        var session = provider.GetRequiredService<IDatabaseSession>();
        Assert.Equal(UnlockResult.Success, await session.UnlockAsync(TestDatabase.Password));

        Assert.Equal(1, session.ResplitReceiptBookings);
        await using var check = provider.GetRequiredService<IUnitOfWorkFactory>().Create();
        Assert.Equal([(-1.09m, (int?)food), (-2.95m, drugstore), (-2.48m, food)],
            (await check.Transactions.FindAsync(id))!.Splits.OrderBy(s => s.Id).Select(s => (s.Amount, s.CategoryId)));
    }

    [Fact]
    public async Task Unlock_WithoutPendingMarker_LeavesBookingsAlone()
    {
        await using var db = await TestDatabase.CreateAsync(DatabasePath);
        await using var provider = new ServiceCollection().AddMoneyPennyData(db.Path).BuildServiceProvider();
        var session = provider.GetRequiredService<IDatabaseSession>();

        Assert.Equal(UnlockResult.Success, await session.UnlockAsync(TestDatabase.Password));
        Assert.Equal(0, session.ResplitReceiptBookings);
    }

    private static void Execute(string path, string sql)
    {
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Password = TestDatabase.Password, Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
