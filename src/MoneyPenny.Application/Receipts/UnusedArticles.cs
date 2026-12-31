using MoneyPenny.Application.Abstractions;

namespace MoneyPenny.Application.Receipts;

/// <summary>
/// Räumt Artikel auf, die auf keinem Bon mehr stehen – nach dem Ändern oder Löschen eines Bons blieben sie sonst mit 0 Käufen in
/// der Artikelliste zurück. Läuft nach dem Speichern, damit die entfernten Positionen in der Datenbank schon weg sind.
/// </summary>
public static class UnusedArticles
{
    /// <summary>Entfernt die Artikel unter <paramref name="candidates"/> ohne Bonposition und liefert ihre Namen.</summary>
    public static async Task<IReadOnlyList<string>> RemoveAsync(IUnitOfWork uow, IReadOnlyCollection<int> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0)
        {
            return [];
        }
        var unused = await uow.Receipts.GetUnusedArticlesAsync(candidates, ct);
        foreach (var article in unused)
        {
            uow.Receipts.RemoveArticle(article);
        }
        await uow.SaveChangesAsync(ct);
        return unused.Select(a => a.Name).ToList();
    }
}
