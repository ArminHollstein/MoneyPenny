using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Data.Repositories;

internal sealed class ReceiptRepository(MoneyPennyDbContext db) : IReceiptRepository
{
    public Task<Receipt?> FindAsync(int id, CancellationToken ct = default) =>
        db.Receipts.Include(r => r.Items.OrderBy(i => i.Position)).ThenInclude(i => i.Article)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<List<ReceiptImage>> GetImagesAsync(int receiptId, CancellationToken ct = default) =>
        db.ReceiptImages.Where(i => i.ReceiptId == receiptId).OrderBy(i => i.Page).ToListAsync(ct);

    public Task<List<Article>> GetArticlesAsync(CancellationToken ct = default) =>
        db.Articles.Include(a => a.Aliases).OrderBy(a => a.Name).ToListAsync(ct);

    public Task<Article?> FindArticleAsync(int id, CancellationToken ct = default) =>
        db.Articles.Include(a => a.Aliases).FirstOrDefaultAsync(a => a.Id == id, ct);

    /// <summary>Über den eigenen Schlüssel oder einen übernommenen Bontext; der eigene hat Vorrang.</summary>
    public async Task<Article?> FindArticleByKeyAsync(string key, string? merchantKey, CancellationToken ct = default) =>
        await db.Articles.Include(a => a.Aliases).FirstOrDefaultAsync(a => a.Key == key && a.MerchantKey == merchantKey, ct)
        ?? await db.Articles.Include(a => a.Aliases)
            .FirstOrDefaultAsync(a => a.Aliases.Any(x => x.Key == key && x.MerchantKey == merchantKey), ct);

    public Task<Receipt?> FindByTransactionAsync(int transactionId, CancellationToken ct = default) =>
        db.Receipts.Include(r => r.Items.OrderBy(i => i.Position)).ThenInclude(i => i.Article)
            .FirstOrDefaultAsync(r => r.TransactionId == transactionId, ct);

    public Task<List<Receipt>> GetLinkedWithArticlesAsync(IReadOnlyCollection<int> articleIds, int? exceptReceiptId,
        CancellationToken ct = default) =>
        db.Receipts.Include(r => r.Items.OrderBy(i => i.Position)).ThenInclude(i => i.Article)
            .Where(r => r.TransactionId != null && r.Id != exceptReceiptId)
            .Where(r => r.Items.Any(i => i.ArticleId != null && articleIds.Contains(i.ArticleId.Value)))
            .ToListAsync(ct);

    public Task<bool> IsTransactionLinkedAsync(int transactionId, CancellationToken ct = default) =>
        db.Receipts.AnyAsync(r => r.TransactionId == transactionId, ct);

    public Task<List<Receipt>> GetUnlinkedAsync(CancellationToken ct = default) =>
        db.Receipts.AsNoTracking().Include(r => r.Items).Where(r => r.TransactionId == null).ToListAsync(ct);

    public void Add(Receipt receipt) => db.Receipts.Add(receipt);

    public void Remove(Receipt receipt) => db.Receipts.Remove(receipt);

    public void AddArticle(Article article) => db.Articles.Add(article);

    public async Task<List<ReceiptProfile>> GetProfilesAsync(CancellationToken ct = default) =>
        (await db.ReceiptProfiles.ToListAsync(ct)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public Task<ReceiptProfile?> FindProfileAsync(int id, CancellationToken ct = default) =>
        db.ReceiptProfiles.FirstOrDefaultAsync(p => p.Id == id, ct);

    public void AddProfile(ReceiptProfile profile) => db.ReceiptProfiles.Add(profile);

    public void RemoveProfile(ReceiptProfile profile) => db.ReceiptProfiles.Remove(profile);

    /// <summary>Lädt die ganzen Bons mit ihren Positionen, weil ein Rabatt als eigene Zeile unter dem Artikel steht.</summary>
    public async Task<List<ArticlePurchase>> GetPurchasesAsync(int? articleId = null, CancellationToken ct = default)
    {
        var receipts = await db.Receipts.AsNoTracking().Include(r => r.Items)
            .Where(r => r.Items.Any(i => i.ArticleId != null && (articleId == null || i.ArticleId == articleId)))
            .ToListAsync(ct);
        return receipts
            .SelectMany(r => r.Items
                .Where(i => i.ArticleId != null && (articleId == null || i.ArticleId == articleId))
                .Select(i => (Receipt: r, Item: i, Discount: r.DiscountBelow(i))))
            .Select(x => new ArticlePurchase(x.Item.ArticleId!.Value, x.Receipt.Id, x.Receipt.PurchaseDate, x.Receipt.Merchant,
                x.Item.Amount + x.Discount, x.Item.Quantity, x.Item.UnitPriceOrAmount, x.Discount, x.Receipt.Total))
            .ToList();
    }

    public Task<List<ReceiptItem>> GetItemsOfArticleAsync(int articleId, CancellationToken ct = default) =>
        db.ReceiptItems.Where(i => i.ArticleId == articleId).ToListAsync(ct);

    public Task<List<Article>> GetUnusedArticlesAsync(IReadOnlyCollection<int> articleIds, CancellationToken ct = default) =>
        db.Articles.Include(a => a.Aliases)
            .Where(a => articleIds.Contains(a.Id) && !db.ReceiptItems.Any(i => i.ArticleId == a.Id))
            .ToListAsync(ct);

    public void RemoveArticle(Article article) => db.Articles.Remove(article);

    public Task<List<DismissedArticlePair>> GetDismissedArticlePairsAsync(CancellationToken ct = default) =>
        db.DismissedArticlePairs.ToListAsync(ct);

    public void AddDismissedArticlePair(DismissedArticlePair pair) => db.DismissedArticlePairs.Add(pair);

    public async Task<HashSet<string>> GetKnownFileHashesAsync(CancellationToken ct = default) =>
        (await db.ReceiptFiles.Select(f => f.Hash).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

    public Task<ReceiptFile?> FindFileAsync(string hash, CancellationToken ct = default) =>
        db.ReceiptFiles.FirstOrDefaultAsync(f => f.Hash == hash, ct);

    public void AddFile(ReceiptFile file) => db.ReceiptFiles.Add(file);

    public async Task<(int Count, long Bytes)> GetImageStorageAsync(CancellationToken ct = default) =>
        (await db.ReceiptImages.CountAsync(ct), await db.ReceiptImages.SumAsync(i => (long)i.Data.Length, ct));

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<string>>> GetArticlesByTransactionAsync(CancellationToken ct = default)
    {
        // Als Join formuliert: SelectMany über die Navigation bräuchte APPLY, das SQLite nicht kann.
        var rows = await db.ReceiptItems
            .Join(db.Receipts.Where(r => r.TransactionId != null), i => i.ReceiptId, r => r.Id,
                (i, r) => new { TransactionId = r.TransactionId!.Value, i.Text, Name = i.Article != null ? i.Article.Name : null })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.TransactionId).ToDictionary(g => g.Key,
            g => (IReadOnlyList<string>)g.SelectMany(r => new[] { r.Name, r.Text }).OfType<string>().Distinct().ToList());
    }
}
