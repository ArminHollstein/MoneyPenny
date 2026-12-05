using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Ein Artikel, wie er auf Kassenbons steht – gehört immer zu einer Kategorie, nach der die Bonpositionen die Buchung
/// aufteilen. Derselbe Kurztext kann bei verschiedenen Händlern Verschiedenes bedeuten; deshalb optional je Händler.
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
}
