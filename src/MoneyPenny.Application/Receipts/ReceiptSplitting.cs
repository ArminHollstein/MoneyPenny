using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Receipts;

/// <summary>Teilt Buchungen nach den Positionen ihres Bons auf – gemeinsam für Bon- und Artikelpflege.</summary>
internal static class ReceiptSplitting
{
    public static IReadOnlyList<SplitLine> Splits(Receipt receipt, decimal transactionAmount) =>
        ReceiptSplitBuilder.Build(receipt.Lines(), transactionAmount);

    /// <summary>
    /// Teilt die verknüpften Buchungen aller Bons mit diesen Artikeln neu auf (außer <paramref name="exceptReceiptId"/>). Die
    /// Artikel sind im selben Kontext geladen, eine eben geänderte Kategorie gilt also schon. Liefert die Zahl der Buchungen.
    /// </summary>
    public static async Task<int> ResplitLinkedAsync(IUnitOfWork uow, IReadOnlyCollection<int> articleIds, int? exceptReceiptId,
        CancellationToken ct) => (await ResplitLinkedIdsAsync(uow, articleIds, exceptReceiptId, ct)).Count;

    /// <summary>Wie <see cref="ResplitLinkedAsync"/>, liefert aber die Ids der neu aufgeteilten Buchungen (für „Anzeigen“).</summary>
    public static async Task<IReadOnlyList<int>> ResplitLinkedIdsAsync(IUnitOfWork uow, IReadOnlyCollection<int> articleIds,
        int? exceptReceiptId, CancellationToken ct)
    {
        if (articleIds.Count == 0)
        {
            return [];
        }
        var ids = new List<int>();
        foreach (var receipt in await uow.Receipts.GetLinkedWithArticlesAsync(articleIds, exceptReceiptId, ct))
        {
            if (await uow.Transactions.FindAsync(receipt.TransactionId!.Value, ct) is { Kind: TransactionKind.Regular } transaction)
            {
                transaction.SetAmountAndSplits(transaction.Amount, Splits(receipt, transaction.Amount));
                ids.Add(transaction.Id);
            }
        }
        return ids;
    }
}
