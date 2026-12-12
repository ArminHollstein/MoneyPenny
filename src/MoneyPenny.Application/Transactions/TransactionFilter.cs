using MoneyPenny.Application.Transactions.Search;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions;

/// <summary>Art einer Buchung für den Filter; Einnahme und Ausgabe unterscheiden sich nur im Vorzeichen.</summary>
public enum TransactionType
{
    Income,
    Expense,
    Transfer,
    SecurityTrade,
    Valuation,
}

public sealed record TransactionFilter
{
    public int? AccountId { get; init; }
    public DateRange Range { get; init; } = DateRange.All;

    /// <summary>Suchtext mit Kennungen, Logik und Regex, siehe <see cref="SearchQuery"/>; einfache Begriffe sind UND-verknüpft.</summary>
    public string? SearchText { get; init; }

    /// <summary>Kategorie inkl. aller Unterkategorien.</summary>
    public int? CategoryId { get; init; }
    public bool OnlyUncategorized { get; init; }

    /// <summary>Nur genau diese Buchungen – z. B. die, die eine Meldung betrifft („3 Buchungen kategorisiert“).</summary>
    public IReadOnlySet<int>? Ids { get; init; }

    /// <summary>Nur Buchungen, die seit diesem Zeitpunkt angelegt oder geändert wurden; sortiert nach Änderung.</summary>
    public DateTime? ChangedSince { get; init; }

    /// <summary>Nur Buchungen dieser Art (Regel: <see cref="TransactionTypeRule"/>); <c>null</c>: alle.</summary>
    public TransactionType? Type { get; init; }

    /// <summary>Betrag ohne Vorzeichen, Grenze eingeschlossen.</summary>
    public decimal? MinAmount { get; init; }

    /// <summary>Betrag ohne Vorzeichen, Grenze eingeschlossen.</summary>
    public decimal? MaxAmount { get; init; }
}

/// <summary>Prüft eine Buchung gegen einen <see cref="TransactionFilter"/>.</summary>
public sealed class TransactionFilterEvaluator
{
    private readonly TransactionFilter _filter;
    private readonly SearchContext _search;
    private readonly IReadOnlySet<int>? _categoryIds;
    private readonly SearchQuery _query;

    /// <param name="receiptArticles">Artikel je Buchung mit Kassenbon, für <c>bon:</c> und <c>artikel:</c> (siehe <see cref="NeedsReceipts"/>).</param>
    /// <exception cref="SearchQueryException">Der Suchtext lässt sich nicht lesen.</exception>
    public TransactionFilterEvaluator(TransactionFilter filter, CategoryHierarchy categories,
        IReadOnlyDictionary<int, IReadOnlyList<string>>? receiptArticles = null)
    {
        _filter = filter;
        _search = new SearchContext(new CategoryClassifier(categories), receiptArticles);
        _categoryIds = filter.CategoryId is { } id ? categories.SelfAndDescendantIds(id) : null;
        _query = SearchQuery.Parse(filter.SearchText);
    }

    public bool Matches(Transaction t) =>
        MatchesAccount(t)
        && _filter.Range.Contains(t.BookingDate)
        && (_filter.Ids is null || _filter.Ids.Contains(t.Id))
        && (_filter.ChangedSince is null || t.LastChangedAt >= _filter.ChangedSince)
        && (!_filter.OnlyUncategorized || (t.Kind == TransactionKind.Regular && !t.IsCategorized))
        && (_categoryIds is null || t.Splits.Any(s => s.CategoryId is { } c && _categoryIds.Contains(c)))
        && (_filter.Type is not { } type || TransactionTypeRule.Matches(t, type))
        && (_filter.MinAmount is null || Math.Abs(t.Amount) >= _filter.MinAmount)
        && (_filter.MaxAmount is null || Math.Abs(t.Amount) <= _filter.MaxAmount)
        && _query.Matches(t, _search);

    /// <summary>Nur mit Suchtext werden die Bon-Daten gebraucht – Begriffe ohne Kennung durchsuchen auch die Artikel.</summary>
    public static bool NeedsReceipts(TransactionFilter filter) => !string.IsNullOrWhiteSpace(filter.SearchText);

    /// <summary>
    /// Ohne Kontofilter bleiben Buchungen archivierter Konten außen vor; ein gewähltes Konto oder gezielt genannte Buchungen
    /// (z. B. aus einer Meldung) zeigen sie weiterhin.
    /// </summary>
    private bool MatchesAccount(Transaction t) => _filter.AccountId is { } accountId
        ? t.AccountId == accountId
        : _filter.Ids is not null || t.Account is not { IsArchived: true };
}
