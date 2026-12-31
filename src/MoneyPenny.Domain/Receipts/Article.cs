using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Ein Artikel, wie er auf Kassenbons steht – gehört immer zu einer Kategorie, nach der die Bonpositionen die Buchung
/// aufteilen. Derselbe Kurztext kann bei verschiedenen Händlern Verschiedenes bedeuten; deshalb optional je Händler.
/// Nach dem Zusammenführen erkennt der Artikel zusätzlich die Bontexte der aufgenommenen Artikel (<see cref="Aliases"/>).
/// </summary>
public class Article : Entity
{
    /// <summary>Anzeigename, anfangs der Text vom Bon (z. B. „JA H-Milch 1,5%“), umbenennbar.</summary>
    public string Name { get; private set; } = "";

    /// <summary>Vergleichsschlüssel aus dem Bontext (<see cref="ArticleKey.Normalize"/>), mit dem neue Positionen den Artikel finden.</summary>
    public string Key { get; private set; } = "";

    /// <summary>Händler als <c>CounterpartyKey</c>; <c>null</c> = bei jedem Händler derselbe Artikel.</summary>
    public string? MerchantKey { get; private set; }

    public int? CategoryId { get; set; }
    public Category? Category { get; set; }

    /// <summary>Weitere Bontexte, an denen neue Positionen diesen Artikel erkennen – aus zusammengeführten Artikeln.</summary>
    public List<ArticleAlias> Aliases { get; private set; } = [];

    public static Article Create(string receiptText, string? merchantKey, int? categoryId)
    {
        var key = ArticleKey.Normalize(receiptText);
        if (key.Length == 0)
        {
            throw new DomainException("Ein Artikel braucht einen Namen.");
        }
        return new Article
        {
            Name = receiptText.Trim(),
            Key = key,
            MerchantKey = string.IsNullOrWhiteSpace(merchantKey) ? null : merchantKey,
            CategoryId = categoryId,
        };
    }

    /// <summary>Nur der Anzeigename ändert sich; der Schlüssel bleibt, damit derselbe Bontext den Artikel weiter findet.</summary>
    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Ein Artikel braucht einen Namen.");
        }
        Name = name.Trim();
    }

    /// <summary>Erkennt der Artikel diesen Bontext-Schlüssel bei diesem Händler (<c>null</c> = händlerübergreifend)?</summary>
    public bool Matches(string key, string? merchantKey) =>
        (Key == key && MerchantKey == merchantKey) || Aliases.Any(a => a.Key == key && a.MerchantKey == merchantKey);

    /// <summary>Hat der Artikel diesen Bontext gelernt (Zusammenführen oder Zuordnung im Bon-Dialog)?</summary>
    public bool KnowsAsAlias(string key, string? merchantKey) => Aliases.Any(a => a.Key == key && a.MerchantKey == merchantKey);

    /// <summary>
    /// Merkt sich einen Bontext, den der Nutzer diesem Artikel zugeordnet hat, damit der nächste Bon ihn direkt erkennt.
    /// Ein händlerübergreifender Artikel lernt ihn händlerübergreifend. <c>false</c>, wenn er ihn schon kennt.
    /// </summary>
    public bool LearnReceiptText(string receiptText, string? merchantKey)
    {
        var key = ArticleKey.Normalize(receiptText);
        var merchant = MerchantKey is null || string.IsNullOrWhiteSpace(merchantKey) ? null : merchantKey;
        if (key.Length == 0 || Matches(key, merchant))
        {
            return false;
        }
        Aliases.Add(new ArticleAlias { Key = key, MerchantKey = merchant });
        return true;
    }

    /// <summary>Vergisst einen gelernten Bontext – er gehört jetzt zu einem anderen Artikel.</summary>
    public void ForgetAlias(string key, string? merchantKey) =>
        Aliases.RemoveAll(a => a.Key == key && a.MerchantKey == merchantKey);

    /// <summary>
    /// Der Artikel zu einem Bontext-Schlüssel beim Händler. Ein gelernter Bontext geht dem ursprünglichen Schlüssel vor: Hat der
    /// Nutzer den Text einem anderen Artikel zugeordnet, gilt seine Wahl, auch wenn der früher angelegte Artikel noch existiert.
    /// </summary>
    public static Article? FindByKey(IEnumerable<Article> articles, string key, string? merchantKey)
    {
        var list = articles as IReadOnlyCollection<Article> ?? articles.ToList();
        return list.FirstOrDefault(a => a.KnowsAsAlias(key, merchantKey)) ?? list.FirstOrDefault(a => a.Matches(key, merchantKey));
    }

    /// <summary>Kennt der Artikel diesen Schlüssel – bei irgendeinem Händler?</summary>
    public bool HasKey(string key) => Key == key || Aliases.Any(a => a.Key == key);

    /// <summary>
    /// Übernimmt beim Zusammenführen Schlüssel und weitere Bontexte von <paramref name="source"/>, damit künftige Bons mit diesen
    /// Texten bei diesem Artikel landen. Doppelte und der eigene Schlüssel werden übersprungen.
    /// </summary>
    public void AbsorbKeysOf(Article source)
    {
        if (ReferenceEquals(source, this))
        {
            throw new DomainException("Ein Artikel lässt sich nicht mit sich selbst zusammenführen.");
        }
        foreach (var (key, merchantKey) in source.Aliases.Select(a => (a.Key, a.MerchantKey)).Prepend((source.Key, source.MerchantKey)))
        {
            if (!Matches(key, merchantKey))
            {
                Aliases.Add(new ArticleAlias { Key = key, MerchantKey = merchantKey });
            }
        }
    }
}

/// <summary>Ein weiterer Bontext-Schlüssel eines Artikels (aus einem zusammengeführten Artikel), optional je Händler.</summary>
public class ArticleAlias : Entity
{
    public int ArticleId { get; set; }
    public string Key { get; set; } = "";
    public string? MerchantKey { get; set; }
}
