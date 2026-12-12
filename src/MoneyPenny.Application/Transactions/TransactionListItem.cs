using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions;

public sealed record TransactionListItem(
    int Id,
    int AccountId,
    string AccountName,
    DateOnly BookingDate,
    DateOnly? ValueDate,
    string Counterparty,
    string Purpose,
    string? Notes,
    decimal Amount,
    TransactionKind Kind,
    string CategoryText,
    string? CategoryColor,
    bool IsCategorized,
    bool IsSplit,
    IReadOnlyList<string> Tags,
    decimal? RunningBalance,
    string? CounterpartyIban = null,
    string? BookingText = null,
    bool IsPending = false,
    bool IsBeforeOpening = false)
{
    /// <summary>
    /// Gegenseite für Listen. Bei Umbuchungen ist sie ein eigenes Konto; der Pfeil zeigt die Richtung („→ Sparbrief“ beim
    /// Abgang, „← Extra-Konto“ beim Zugang), damit sie nicht wie das Konto der Buchung gelesen wird.
    /// </summary>
    public string CounterpartyDisplay => Kind == TransactionKind.Transfer
        ? (Amount < 0 ? "→ " : "← ") + Counterparty
        : Counterparty;
}

/// <summary>Bereitet eine Buchung für Listen auf (Kategoriepfad, Farbe, Tags).</summary>
public sealed class TransactionListItemMapper(CategoryHierarchy categories)
{
    public TransactionListItem Map(Transaction t, decimal? runningBalance = null)
    {
        var (text, color) = DescribeCategory(t);
        return new TransactionListItem(
            t.Id, t.AccountId, t.Account?.Name ?? "", t.BookingDate, t.ValueDate,
            t.Counterparty, t.Purpose, t.Notes, t.Amount, t.Kind,
            text, color, t.IsCategorized || t.Kind != TransactionKind.Regular, t.IsSplit,
            t.Tags.Select(tag => tag.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList(),
            runningBalance, t.CounterpartyIban, t.BookingText, t.IsPending, t.Account?.IsBeforeOpening(t.BookingDate) ?? false);
    }

    public const string ValuationText = "Wertentwicklung";

    private (string Text, string? Color) DescribeCategory(Transaction t)
    {
        if (t.Kind == TransactionKind.Transfer)
        {
            return ("Umbuchung", null);
        }
        if (t.Kind == TransactionKind.SecurityTrade)
        {
            return ("Wertpapierhandel", null);
        }
        if (t.Kind == TransactionKind.Valuation)
        {
            return (ValuationText, null);
        }
        if (t.IsSplit)
        {
            return ($"Aufgeteilt ({t.Splits.Count})", null);
        }
        if (t.SingleCategoryId is { } id && categories.Find(id) is not null)
        {
            return (categories.PathOf(id), categories.ColorOf(id));
        }
        return ("Unkategorisiert", null);
    }
}
