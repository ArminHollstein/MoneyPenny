using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Domain.Transactions;

/// <summary>Stand einer Vormerkung, bevor die Bankbuchung sie gebucht hat (<see cref="Transaction.MarkBooked"/>).</summary>
public sealed record PendingSnapshot(
    DateOnly BookingDate,
    DateOnly? ValueDate,
    decimal Amount,
    string Counterparty,
    string? CounterpartyIban,
    string Purpose,
    string? BookingText,
    TransactionKind Kind,
    IReadOnlyList<SplitLine> Splits);

/// <summary>
/// Merkt sich je Import, welche Vormerkung er gebucht hat und wie sie vorher aussah – damit „Import rückgängig“
/// sie wieder zur Vormerkung macht, statt sie zu löschen. Wird mit dem Import oder der Buchung entfernt.
/// </summary>
public class PendingRestorePoint : Entity
{
    public int TransactionId { get; set; }
    public int ImportBatchId { get; set; }
    public ImportBatch? ImportBatch { get; set; }
    public PendingSnapshot Snapshot { get; set; } = null!;
}
