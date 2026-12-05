using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Resolving;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class ArticleTools(
    DatabaseAccess database,
    ArticleService articles,
    CategoryService categories,
    TransactionMasker masker,
    TimeProvider time)
{
    public const int DefaultLimit = 30;
    public const int MaxLimit = 200;

    /// <summary>Bis zu so vielen Artikeln kommt der Preisverlauf mit – mehr würde die Antwort aufblähen.</summary>
    public const int HistoryUpTo = 5;

    [McpServerTool(Name = "article_spending", Title = "Ausgaben je Artikel", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Ausgaben je Artikel aus eingelesenen Kassenbons (nicht aus Bankbuchungen): Anzahl Käufe, Summe (Rabatte abgezogen), erster, "
                 + "letzter und durchschnittlicher regulärer Preis je Stück bzw. kg, Händler. Sortiert nach Ausgaben, größte zuerst. "
                 + "Ohne from/to die letzten zwölf Monate (Kaufdatum laut Bon). Bei höchstens fünf Treffern mit Preisverlauf – "
                 + "für Fragen wie „Wie hat sich der Kaffeepreis entwickelt?“ text verwenden. Händler, die wie Privatpersonen "
                 + "aussehen, erscheinen als „Gegenseite #n“. Leer, wenn noch keine Kassenbons eingelesen wurden.")]
    public async Task<ArticleSpendingResult> ArticleSpending(
        [Description("Erster Tag, Format JJJJ-MM-TT.")] DateOnly? from = null,
        [Description("Letzter Tag, Format JJJJ-MM-TT.")] DateOnly? to = null,
        [Description("Kategorie als Pfad oder Name wie in list_categories; schließt Unterkategorien ein.")] string? category = null,
        [Description("Wörter, die alle im Artikelnamen vorkommen müssen, z. B. „kaffee“.")] string? text = null,
        [Description("Höchstzahl zurückgegebener Artikel (Standard 30, höchstens 200).")] int limit = DefaultLimit,
        CancellationToken ct = default)
    {
        if (limit is < 1 or > MaxLimit)
        {
            throw new McpException($"limit muss zwischen 1 und {MaxLimit} liegen.");
        }
        var period = ReportPeriod.Resolve(from, to, time);
        await database.EnsureOpenAsync(ct);

        var hierarchy = await categories.GetHierarchyAsync(ct);
        var categoryIds = category is null ? null : hierarchy.SelfAndDescendantIds(CategoryResolver.Resolve(hierarchy, category).Id);
        var terms = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var selected = (await articles.GetOverviewAsync(ct))
            .Where(a => categoryIds is null || (a.CategoryId is { } id && categoryIds.Contains(id)))
            .Where(a => terms.All(t => a.Name.Contains(t, StringComparison.CurrentCultureIgnoreCase)))
            .ToDictionary(a => a.Id);
        var purchases = (await articles.GetPurchasesBetweenAsync(period.From, period.To, ct))
            .Where(p => selected.ContainsKey(p.ArticleId))
            .GroupBy(p => p.ArticleId)
            .ToList();

        var withHistory = purchases.Count <= HistoryUpTo;
        var spending = purchases
            .Select(g => Summarize(selected[g.Key], g.OrderBy(p => p.Date).ThenBy(p => p.ReceiptId).ToList(), withHistory,
                CategoryPath(hierarchy, selected[g.Key].CategoryId)))
            .OrderByDescending(a => a.Spent)
            .ThenBy(a => a.Article, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new ArticleSpendingResult(period.From, period.To, spending.Count, spending.Sum(a => a.Spent), spending.Count > limit,
            spending.Take(limit).ToList());
    }

    private ArticleSpending Summarize(ArticleOverview article, IReadOnlyList<Application.Abstractions.ArticlePurchase> bought,
        bool withHistory, string categoryPath)
    {
        var merchants = bought.Select(p => MaskMerchant(p.Merchant)).Distinct().ToList();
        return new ArticleSpending(
            PurposeMasker.Mask(article.Name),
            categoryPath,
            merchants,
            bought.Count,
            bought.Sum(p => p.Amount),
            bought[0].UnitPrice,
            bought[^1].UnitPrice,
            Math.Round(bought.Average(p => p.UnitPrice), 2, MidpointRounding.AwayFromZero),
            bought[^1].Date,
            withHistory ? bought.Select(p => new ArticlePricePoint(p.Date, p.UnitPrice, MaskMerchant(p.Merchant))).ToList() : null);
    }

    private static string CategoryPath(Domain.Categories.CategoryHierarchy hierarchy, int? categoryId) =>
        categoryId is { } id && hierarchy.Find(id) is not null ? hierarchy.PathOf(id) : "Ohne Kategorie";

    /// <summary>Dieselbe Regel wie bei Buchungen: Firmen mit Namen, sonst ein Pseudonym.</summary>
    private string MaskMerchant(string merchant) => masker.MaskName(merchant, null).Text;
}
