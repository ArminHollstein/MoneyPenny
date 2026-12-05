// Erzeugt eine verschlüsselte Beispiel-Datenbank mit erfundenen Daten (3 Jahre Historie).
// Aufruf aus dem Repo-Stamm:  dotnet run --project build/SampleData [-- <Zieldatei>]
// Standard-Ziel: artifacts/sample/beispiel.db, Passwort: test
// Starten mit:   MoneyPenny.exe --db artifacts\sample\beispiel.db   (Debug-Build: MONEYPENNY_DEV_PASSWORD=test)

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MoneyPenny.Data;
using MoneyPenny.Data.Persistence;
using MoneyPenny.SampleData;

const string password = "test";
var target = args.FirstOrDefault() ?? Path.Combine(FindRepoRoot(), "artifacts", "sample", "beispiel.db");
target = Path.GetFullPath(target);

Directory.CreateDirectory(Path.GetDirectoryName(target)!);
foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
{
    File.Delete(target + suffix);
}

var session = new DatabaseSession(new DatabaseOptions { DatabasePath = target });
await session.CreateAsync(password);

var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = target,
    Password = password,
    ForeignKeys = true,
    Pooling = false,
}.ToString();

await using (var db = new MoneyPennyDbContext(new DbContextOptionsBuilder<MoneyPennyDbContext>().UseSqlite(connectionString).Options))
{
    await new SampleDataBuilder(db, DateOnly.FromDateTime(DateTime.Today)).BuildAsync();
    await PrintSummaryAsync(db);
}

SqliteConnection.ClearAllPools();
Console.WriteLine($"Beispiel-Datenbank: {target}");
Console.WriteLine($"Passwort: {password}");
return 0;

static async Task PrintSummaryAsync(MoneyPennyDbContext db)
{
    Console.WriteLine($"Buchungen: {await db.Transactions.CountAsync()} (unkategorisiert: {await db.Transactions.CountAsync(t => t.Splits.Any(s => s.CategoryId == null))}), " +
                      $"Umbuchungen: {await db.Transfers.CountAsync()}, Depotvorgänge: {await db.SecurityTransactions.CountAsync()}, Kurse: {await db.SecurityPrices.CountAsync()}");
    Console.WriteLine($"Vormerkungen: {await db.Transactions.CountAsync(t => t.IsPending)}, Importe: {await db.ImportBatches.CountAsync()}, " +
                      $"Kassenbons: {await db.Receipts.CountAsync()} (verknüpft: {await db.Receipts.CountAsync(r => r.TransactionId != null)}), " +
                      $"Artikel: {await db.Articles.CountAsync()}, Bon-Formate: {await db.ReceiptProfiles.CountAsync()}");
    foreach (var account in await db.Accounts.OrderBy(a => a.SortOrder).ToListAsync())
    {
        var sum = (await db.Transactions.Where(t => t.AccountId == account.Id).Select(t => t.Amount).ToListAsync()).Sum();
        Console.WriteLine($"  {account.Name,-20} Saldo {account.OpeningBalance + sum,12:N2}");
    }
}

static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "MoneyPenny.sln")))
        {
            return dir.FullName;
        }
    }
    throw new InvalidOperationException("Repo-Stamm (MoneyPenny.sln) nicht gefunden.");
}
