using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.SampleData;

/// <summary>Vormerkungen und Kontoauszug-Importe des Girokontos (für „Import rückgängig“, Suche nach Importdatei und Erinnerungen).</summary>
internal sealed partial class SampleDataBuilder
{
    /// <summary>So viele Tage hinkt der letzte Import hinterher – jüngere Buchungen kennt die Bank noch nicht.</summary>
    private const int ImportLagDays = 3;

    /// <summary>
    /// Eine frische Vormerkung auf der Kreditkarte und eine überfällige auf dem Girokonto: Der letzte Import ist längst darüber
    /// hinweg, ohne sie zu buchen – das meldet die Erinnerung. Die Vormerkung mit Kassenbon legt <see cref="AddReceiptsAsync"/> an.
    /// </summary>
    private void AddPendingBookings()
    {
        Add(_card, Today.AddDays(-1), -42.80m, "Sushi Bar Kyoto", "Kreditkartenzahlung", "Restaurant & Café").MarkPending();
        Add(_checking, Today.AddDays(-18), -59.90m, "Online-Shop Beispiel", "Bestellung 4711", "Elektronik").MarkPending();
    }

    /// <summary>Je Monat eine Umsatzanzeige des Girokontos, wie vom CSV-Import angelegt; die letzten Tage fehlen noch.</summary>
    private void AddImportBatches()
    {
        var imported = Db.ChangeTracker.Entries<Transaction>()
            .Select(e => e.Entity)
            .Where(t => t.AccountId == _checking.Id && !t.IsPending && t.BookingDate <= Today.AddDays(-ImportLagDays))
            .GroupBy(t => new DateOnly(t.BookingDate.Year, t.BookingDate.Month, 1))
            .OrderBy(g => g.Key);
        var number = 0;
        foreach (var month in imported)
        {
            var end = month.Key.AddMonths(1).AddDays(-1);
            var batch = new ImportBatch
            {
                AccountId = _checking.Id,
                FileName = $"Umsatzanzeige_Girokonto_{month.Key:yyyy-MM}.csv",
                ImportedAt = (end < Today ? end.AddDays(2) : Today).ToDateTime(new TimeOnly(19, 30)),
                RowCount = month.Count(),
            };
            Db.ImportBatches.Add(batch);
            foreach (var transaction in month)
            {
                transaction.ImportBatch = batch;
                transaction.ImportHash = $"beispiel:{++number:D5}";
            }
        }
    }
}
