using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Categorization;

/// <summary>
/// Die Felder einer Buchung, die für einen Kategorie-Vorschlag zählen – auch für Zeilen, die noch keine
/// <see cref="Transaction"/> sind (Import-Vorschau).
/// </summary>
public sealed record BookingFacts(
    DateOnly Date,
    decimal Amount,
    string Counterparty,
    string? CounterpartyIban,
    string Purpose,
    string? BookingText)
{
    public int Sign => Math.Sign(Amount);

    public static BookingFacts From(Transaction transaction) => new(transaction.BookingDate, transaction.Amount,
        transaction.Counterparty, transaction.CounterpartyIban, transaction.Purpose, transaction.BookingText);
}

/// <summary>Eine kategorisierte Buchung aus dem Verlauf – die Lernbasis der Vorschläge.</summary>
public sealed record CategorizedBooking(
    DateOnly Date,
    decimal Amount,
    string Counterparty,
    string? CounterpartyIban,
    string Purpose,
    string? BookingText,
    int CategoryId)
{
    public BookingFacts Facts => new(Date, Amount, Counterparty, CounterpartyIban, Purpose, BookingText);

    /// <summary>Lernbasis sind nur reguläre, nicht aufgeteilte, kategorisierte Buchungen; sonst <c>null</c>.</summary>
    public static CategorizedBooking? From(Transaction transaction) =>
        transaction is { Kind: TransactionKind.Regular, IsSplit: false, SingleCategoryId: { } categoryId }
            ? new(transaction.BookingDate, transaction.Amount, transaction.Counterparty, transaction.CounterpartyIban,
                transaction.Purpose, transaction.BookingText, categoryId)
            : null;
}
