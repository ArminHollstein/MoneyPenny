using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Application.Receipts;

/// <summary>Ein Artikel mit Kennzahlen über alle Bons; <see cref="LastUnitPrice"/> vom jüngsten Kauf.</summary>
public sealed record ArticleOverview(int Id, string Name, string? MerchantKey, int? CategoryId, int Purchases, decimal Spent,
    DateOnly? LastPurchase, decimal? LastUnitPrice);

/// <summary>
/// Pflege der Artikel aus den Kassenbons: Übersicht und Preisverlauf, Umbenennen, Kategorie ändern, Zusammenführen und die
/// Aufteilung verknüpfter Buchungen nach den aktuellen Artikelkategorien neu berechnen.
/// </summary>
public sealed class ArticleService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<ArticleOverview>> GetOverviewAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var purchases = (await uow.Receipts.GetPurchasesAsync(ct: ct)).ToLookup(p => p.ArticleId);
        return (await uow.Receipts.GetArticlesAsync(ct)).Select(a =>
        {
            var bought = purchases[a.Id].ToList();
            var last = bought.OrderByDescending(p => p.Date).ThenByDescending(p => p.ReceiptId).FirstOrDefault();
            return new ArticleOverview(a.Id, a.Name, a.MerchantKey, a.CategoryId, bought.Count, bought.Sum(p => p.Amount), last?.Date,
                last?.UnitPrice);
        }).ToList();
    }

    /// <summary>Alle Käufe des Artikels, ältester zuerst – für den Preisverlauf.</summary>
    public async Task<IReadOnlyList<ArticlePurchase>> GetPurchasesAsync(int articleId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Receipts.GetPurchasesAsync(articleId, ct)).OrderBy(p => p.Date).ThenBy(p => p.ReceiptId).ToList();
    }

    /// <summary>Alle Käufe aller Artikel im Zeitraum (Kaufdatum laut Bon) – für Auswertungen wie das MCP-Werkzeug.</summary>
    public async Task<IReadOnlyList<ArticlePurchase>> GetPurchasesBetweenAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Receipts.GetPurchasesAsync(ct: ct)).Where(p => p.Date >= from && p.Date <= to).ToList();
    }

    /// <summary>Wie viele verknüpfte Buchungen eine Neuaufteilung dieses Artikels beträfe.</summary>
    public async Task<int> CountLinkedAsync(int articleId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Receipts.GetLinkedWithArticlesAsync([articleId], null, ct)).Count;
    }

    /// <summary>
    /// Name und Kategorie ändern; mit <paramref name="resplitLinked"/> werden alle verknüpften Buchungen mit diesem Artikel nach
    /// den aktuellen Kategorien neu aufgeteilt – auch ohne Kategoriewechsel, etwa wenn eine frühere Rückfrage verneint wurde.
    /// Liefert die Zahl neu aufgeteilter Buchungen.
    /// </summary>
    public async Task<int> SaveAsync(int articleId, string name, int? categoryId, bool resplitLinked, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var article = await FindAsync(uow, articleId, ct);
        article.Rename(name);
        article.CategoryId = categoryId;
        var resplit = resplitLinked ? await ReceiptSplitting.ResplitLinkedAsync(uow, [articleId], null, ct) : 0;
        await uow.SaveChangesAsync(ct);
        return resplit;
    }

    /// <summary>
    /// Führt <paramref name="sourceId"/> in <paramref name="targetId"/> zusammen: Alle Käufe gehören danach zum Ziel, dessen Name
    /// und Kategorie bleiben; der Quellartikel wird gelöscht. Mit <paramref name="resplitLinked"/> werden die verknüpften Buchungen
    /// neu aufgeteilt, weil die Käufe jetzt die Kategorie des Ziels haben.
    /// </summary>
    public async Task<int> MergeAsync(int sourceId, int targetId, bool resplitLinked, CancellationToken ct = default)
    {
        if (sourceId == targetId)
        {
            throw new DomainException("Ein Artikel lässt sich nicht mit sich selbst zusammenführen.");
        }
        await using var uow = uowFactory.Create();
        var source = await FindAsync(uow, sourceId, ct);
        var target = await FindAsync(uow, targetId, ct);
        foreach (var item in await uow.Receipts.GetItemsOfArticleAsync(sourceId, ct))
        {
            item.Article = target;
            item.ArticleId = target.Id;
        }
        uow.Receipts.RemoveArticle(source);
        await uow.SaveChangesAsync(ct);

        var resplit = resplitLinked ? await ReceiptSplitting.ResplitLinkedAsync(uow, [targetId], null, ct) : 0;
        await uow.SaveChangesAsync(ct);
        return resplit;
    }

    private static async Task<Article> FindAsync(IUnitOfWork uow, int id, CancellationToken ct) =>
        await uow.Receipts.FindArticleAsync(id, ct) ?? throw new DomainException("Der Artikel existiert nicht mehr.");
}
