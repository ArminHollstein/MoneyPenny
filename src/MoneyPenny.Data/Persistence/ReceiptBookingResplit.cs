using Microsoft.EntityFrameworkCore;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Persistence;

/// <summary>
/// Einmalige Umstellung beim Einspielen der Migration <c>SplitReceiptBookingsPerPosition</c>: Buchungen mit Kassenbon waren
/// je Kategorie aufgeteilt und bekommen nun eine Zeile je Bon-Position (<see cref="ReceiptSplitBuilder"/>).
/// </summary>
internal static class ReceiptBookingResplit
{
    public const string Migration = "SplitReceiptBookingsPerPosition";

    /// <summary>Liefert die Zahl der neu aufgeteilten Buchungen.</summary>
    public static async Task<int> RunAsync(MoneyPennyDbContext db, CancellationToken ct)
    {
        var receipts = await db.Receipts
            .Include(r => r.Items).ThenInclude(i => i.Article)
            .Where(r => r.TransactionId != null)
            .ToListAsync(ct);
        var transactions = await db.Transactions
            .Include(t => t.Splits)
            .Where(t => t.Kind == TransactionKind.Regular && db.Receipts.Any(r => r.TransactionId == t.Id))
            .ToDictionaryAsync(t => t.Id, ct);

        var count = 0;
        foreach (var receipt in receipts)
        {
            if (transactions.TryGetValue(receipt.TransactionId!.Value, out var transaction))
            {
                transaction.SetAmountAndSplits(transaction.Amount, ReceiptSplitBuilder.Build(receipt.Lines(), transaction.Amount));
                count++;
            }
        }
        await db.SaveChangesAsync(ct);
        return count;
    }
}
