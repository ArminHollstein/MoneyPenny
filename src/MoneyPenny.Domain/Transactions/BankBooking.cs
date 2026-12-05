using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Domain.Transactions;

/// <summary>Die Daten einer Bankbuchung aus einem Import, mit denen eine Vormerkung gebucht wird (<see cref="Transaction.MarkBooked"/>).</summary>
public sealed record BankBooking(
    DateOnly BookingDate,
    DateOnly? ValueDate,
    decimal Amount,
    string Counterparty,
    string? CounterpartyIban,
    string Purpose,
    string? BookingText,
    string ImportHash,
    ImportBatch Batch);
