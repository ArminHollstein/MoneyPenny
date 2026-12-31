using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Application.Receipts;

/// <summary>
/// Ein Artikel mit Kennzahlen über alle Bons; <see cref="LastUnitPrice"/> vom jüngsten Kauf. <see cref="AlsoRecognized"/>: weitere
/// Bontexte aus zusammengeführten Artikeln, an denen neue Bons ihn erkennen.
/// </summary>
/// <summary>Zwei Artikel desselben Händlers mit ähnlichem Bontext (<see cref="ArticleSimilarity.FindPairs"/>) – vermutlich doppelt.</summary>
public sealed record PossibleDuplicate(int FirstArticleId, int SecondArticleId, string FirstReceiptText, string SecondReceiptText,
    ArticleSimilarityReason Reason);

public sealed record ArticleOverview(int Id, string Name, string? MerchantKey, int? CategoryId, int Purchases, decimal Spent,
    DateOnly? LastPurchase, decimal? LastUnitPrice, IReadOnlyList<string>? AlsoRecognized = null);

/// <summary>
/// Pflege der Artikel aus den Kassenbons: Übersicht und Preisverlauf, Umbenennen, Kategorie ändern, Zusammenführen, Artikel ohne
/// Käufe entfernen und die Aufteilung verknüpfter Buchungen nach den aktuellen Artikelkategorien neu berechnen.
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
                last?.UnitPrice, a.Aliases.Select(x => x.Key).Distinct().Order(StringComparer.Ordinal).ToList());
        }).ToList();
    }

    /// <summary>Paare ähnlicher Artikel je Händler, ohne die als „nicht doppelt“ markierten.</summary>
    public async Task<IReadOnlyList<PossibleDuplicate>> GetPossibleDuplicatesAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var dismissed = await uow.Receipts.GetDismissedArticlePairsAsync(ct);
        return ArticleSimilarity.FindPairs(await uow.Receipts.GetArticlesAsync(ct))
            .Where(p => !dismissed.Any(d => d.Is(p.First.Id, p.Second.Id)))
            .Select(p => new PossibleDuplicate(p.First.Id, p.Second.Id, p.FirstKey, p.SecondKey, p.Reason))
            .ToList();
    }

    /// <summary>Zwei ähnliche Artikel sind verschiedene – „Mögliche Doppelte“ schlägt sie nicht wieder vor.</summary>
    public async Task DismissDuplicateAsync(int articleId, int otherArticleId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if ((await uow.Receipts.GetDismissedArticlePairsAsync(ct)).Any(d => d.Is(articleId, otherArticleId)))
        {
            return;
        }
        if (await uow.Receipts.FindArticleAsync(articleId, ct) is null || await uow.Receipts.FindArticleAsync(otherArticleId, ct) is null)
        {
            throw new DomainException("Einer der Artikel existiert nicht mehr.");
        }
        uow.Receipts.AddDismissedArticlePair(DismissedArticlePair.Create(articleId, otherArticleId));
        await uow.SaveChangesAsync(ct);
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
    public Task<int> CountLinkedAsync(int articleId, CancellationToken ct = default) => CountLinkedAsync([articleId], ct);

    /// <summary>Wie viele verknüpfte Buchungen eine Neuaufteilung dieser Artikel beträfe; ein Bon mit mehreren zählt einmal.</summary>
    public async Task<int> CountLinkedAsync(IReadOnlyCollection<int> articleIds, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Receipts.GetLinkedWithArticlesAsync(articleIds, null, ct)).Count;
    }

    /// <summary>
    /// Gibt mehreren Artikeln dieselbe Kategorie (<c>null</c> entfernt sie); mit <paramref name="resplitLinked"/> werden alle
    /// verknüpften Buchungen mit einem dieser Artikel neu aufgeteilt. Liefert die Ids der neu aufgeteilten Buchungen.
    /// </summary>
    public async Task<IReadOnlyList<int>> AssignCategoryAsync(IReadOnlyCollection<int> articleIds, int? categoryId, bool resplitLinked,
        CancellationToken ct = default)
    {
        if (articleIds.Count == 0)
        {
            return [];
        }
        await using var uow = uowFactory.Create();
        foreach (var id in articleIds.Distinct())
        {
            (await FindAsync(uow, id, ct)).CategoryId = categoryId;
        }
        var resplit = resplitLinked ? await ReceiptSplitting.ResplitLinkedIdsAsync(uow, articleIds, null, ct) : [];
        await uow.SaveChangesAsync(ct);
        return resplit;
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
    /// Führt <paramref name="sourceId"/> in <paramref name="targetId"/> zusammen – siehe <see cref="MergeManyAsync"/>. Liefert die Zahl
    /// neu aufgeteilter Buchungen.
    /// </summary>
    public async Task<int> MergeAsync(int sourceId, int targetId, bool resplitLinked, CancellationToken ct = default)
    {
        if (sourceId == targetId)
        {
            throw new DomainException("Ein Artikel lässt sich nicht mit sich selbst zusammenführen.");
        }
        return (await MergeManyAsync([sourceId], targetId, null, resplitLinked, ct)).Count;
    }

    /// <summary>
    /// Führt mehrere Artikel in <paramref name="targetId"/> zusammen: Alle Käufe gehören danach zum Ziel, dessen Kategorie bleibt;
    /// mit <paramref name="newName"/> wird es umbenannt. Das Ziel übernimmt die Bontexte der Quellen, damit künftige Bons sie
    /// wiedererkennen; die Quellartikel werden gelöscht. Mit <paramref name="resplitLinked"/> werden die verknüpften Buchungen
    /// neu aufgeteilt, weil die Käufe jetzt die Kategorie des Ziels haben. Liefert die Ids der neu aufgeteilten Buchungen.
    /// </summary>
    public async Task<IReadOnlyList<int>> MergeManyAsync(IReadOnlyCollection<int> sourceIds, int targetId, string? newName, bool resplitLinked,
        CancellationToken ct = default)
    {
        var sources = sourceIds.Where(id => id != targetId).Distinct().ToList();
        if (sources.Count == 0)
        {
            throw new DomainException("Bitte mindestens einen weiteren Artikel zum Zusammenführen wählen.");
        }
        await using var uow = uowFactory.Create();
        var target = await FindAsync(uow, targetId, ct);
        if (!string.IsNullOrWhiteSpace(newName))
        {
            target.Rename(newName);
        }
        foreach (var sourceId in sources)
        {
            var source = await FindAsync(uow, sourceId, ct);
            foreach (var item in await uow.Receipts.GetItemsOfArticleAsync(sourceId, ct))
            {
                item.Article = target;
                item.ArticleId = target.Id;
            }
            target.AbsorbKeysOf(source);
            uow.Receipts.RemoveArticle(source);
        }
        await uow.SaveChangesAsync(ct);

        var resplit = resplitLinked ? await ReceiptSplitting.ResplitLinkedIdsAsync(uow, [targetId], null, ct) : [];
        await uow.SaveChangesAsync(ct);
        return resplit;
    }

    /// <summary>
    /// Entfernt Artikel, die auf keinem Bon stehen (0 Käufe) – etwa nachdem eine Position einem anderen Artikel zugeordnet wurde.
    /// Steht einer noch auf einem Bon, wird nichts gelöscht: Seine Käufe gingen sonst verloren; dafür gibt es das Zusammenführen.
    /// Liefert die Zahl entfernter Artikel.
    /// </summary>
    public async Task<int> DeleteUnusedAsync(IReadOnlyCollection<int> articleIds, CancellationToken ct = default)
    {
        var ids = articleIds.Distinct().ToList();
        await using var uow = uowFactory.Create();
        var unused = await uow.Receipts.GetUnusedArticlesAsync(ids, ct);
        if (ids.Except(unused.Select(a => a.Id)).FirstOrDefault() is var usedId and > 0)
        {
            var used = await FindAsync(uow, usedId, ct);
            throw new DomainException(
                $"„{used.Name}“ steht noch auf Kassenbons und lässt sich nicht entfernen. Zum Aufräumen mit einem anderen Artikel zusammenführen.");
        }
        foreach (var article in unused)
        {
            uow.Receipts.RemoveArticle(article);
        }
        await uow.SaveChangesAsync(ct);
        return unused.Count;
    }

    private static async Task<Article> FindAsync(IUnitOfWork uow, int id, CancellationToken ct) =>
        await uow.Receipts.FindArticleAsync(id, ct) ?? throw new DomainException("Der Artikel existiert nicht mehr.");
}
