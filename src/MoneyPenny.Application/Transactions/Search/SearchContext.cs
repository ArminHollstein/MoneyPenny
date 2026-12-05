using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>
/// Was die Suche neben der Buchung selbst braucht: die Kategorien (Pfade, Kostenart) und zu Buchungen mit verknüpftem
/// Kassenbon dessen Artikel (Namen und Bontexte) – für <c>bon:</c> und <c>artikel:</c>.
/// </summary>
public sealed class SearchContext(CategoryClassifier categories, IReadOnlyDictionary<int, IReadOnlyList<string>>? receiptArticles = null)
{
    public CategoryClassifier Categories => categories;

    public bool HasReceipt(int transactionId) => receiptArticles?.ContainsKey(transactionId) == true;

    public IReadOnlyList<string> ArticlesOf(int transactionId) => receiptArticles?.GetValueOrDefault(transactionId) ?? [];
}
