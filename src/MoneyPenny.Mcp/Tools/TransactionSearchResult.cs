using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tools;

/// <summary>
/// Ergebnis von <c>search_transactions</c>. <see cref="Count"/> und die Summen beziehen sich auf alle Treffer, auch wenn
/// <see cref="Transactions"/> wegen des Limits gekürzt ist (<see cref="Truncated"/>). Umbuchungen und Wertpapierhandel
/// zählen nicht mit. Zufluss und Abfluss summieren nur nach Vorzeichen; anders als die Auswertungen der App verrechnen sie
/// Erstattungen nicht mit den Ausgaben einer Kategorie – dafür gibt es <c>cashflow_report</c>.
/// </summary>
internal sealed record TransactionSearchResult(
    DateOnly? From,
    DateOnly? To,
    int Count,
    int Returned,
    bool Truncated,
    decimal TotalInflow,
    decimal TotalOutflow,
    IReadOnlyList<MaskedTransaction> Transactions)
{
    public static TransactionSearchResult Of(DateOnly? from, DateOnly? to, IReadOnlyList<MaskedTransaction> matches, int limit)
    {
        var regular = matches.Where(t => t.Kind == nameof(Domain.Transactions.TransactionKind.Regular)).ToList();
        var returned = matches.Take(limit).ToList();
        return new TransactionSearchResult(
            from, to, matches.Count, returned.Count, matches.Count > returned.Count,
            regular.Where(t => t.Amount > 0).Sum(t => t.Amount),
            regular.Where(t => t.Amount < 0).Sum(t => t.Amount),
            returned);
    }
}
