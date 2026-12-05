using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Transactions;

/// <summary>
/// Eine Buchung auf einem Konto. Die Kategorisierung liegt immer an den <see cref="Splits"/>;
/// ihre Summe entspricht stets <see cref="Amount"/>.
/// </summary>
public class Transaction : Entity
{
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public DateOnly BookingDate { get; set; }
    public DateOnly? ValueDate { get; set; }
    public decimal Amount { get; private set; }
    public string Counterparty { get; set; } = "";
    public string? CounterpartyIban { get; set; }
    public string Purpose { get; set; } = "";
    public string? BookingText { get; set; }
    public string? Notes { get; set; }
    public TransactionKind Kind { get; set; }
    public int? ImportBatchId { get; set; }
    public Importing.ImportBatch? ImportBatch { get; set; }
    public string? ImportHash { get; set; }
    public int? RecurringTransactionId { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Letzte Änderung (Bearbeiten, Kategorisieren, Verknüpfen); wird beim Speichern automatisch gesetzt.</summary>
    public DateTime? ModifiedAt { get; set; }

    /// <summary>Zuletzt angelegt oder geändert – für „Zuletzt geändert“ auf der Buchungsseite.</summary>
    public DateTime LastChangedAt => ModifiedAt ?? CreatedAt;

    /// <summary>
    /// Vorgemerkt: steht fest, ist aber von der Bank noch nicht gebucht (von Hand oder aus einem Kassenbon angelegt).
    /// Zählt im Kontostand „inkl. Vormerkungen“ und in Auswertungen, nicht im Abgleich mit dem Kontoauszug.
    /// </summary>
    public bool IsPending { get; private set; }

    public List<TransactionSplit> Splits { get; private set; } = [];
    public List<Tag> Tags { get; set; } = [];

    public bool IsSplit => Splits.Count > 1;
    public bool IsCategorized => Splits.Count > 0 && Splits.All(s => s.CategoryId is not null);

    /// <summary>Kategorie, falls die Buchung nicht aufgeteilt ist.</summary>
    public int? SingleCategoryId => IsSplit ? null : Splits.FirstOrDefault()?.CategoryId;

    public bool CountsAsIncomeOrExpense => Kind == TransactionKind.Regular;

    public static Transaction Create(int accountId, DateOnly bookingDate, decimal amount, string counterparty,
        string purpose, int? categoryId = null, TransactionKind kind = TransactionKind.Regular)
    {
        var transaction = new Transaction
        {
            AccountId = accountId,
            BookingDate = bookingDate,
            Counterparty = counterparty,
            Purpose = purpose,
            Kind = kind,
            CreatedAt = DateTime.Now,
        };
        transaction.SetAmount(amount, categoryId);
        return transaction;
    }

    /// <summary>Setzt den Betrag und ersetzt eine eventuelle Aufteilung durch eine einzelne Kategorie.</summary>
    public void SetAmount(decimal amount, int? categoryId) =>
        SetAmountAndSplits(amount, [new SplitLine(amount, categoryId)]);

    public void SetAmountAndSplits(decimal amount, IReadOnlyCollection<SplitLine> lines)
    {
        EnsureSplitsMatch(amount, lines);
        Amount = amount;
        ReplaceSplits(lines);
    }

    public void AssignCategory(int? categoryId)
    {
        if (IsSplit)
        {
            throw new DomainException("Eine aufgeteilte Buchung hat keine einzelne Kategorie.");
        }
        SetAmountAndSplits(Amount, [new SplitLine(Amount, categoryId, Splits.FirstOrDefault()?.Note)]);
    }

    public void MarkPending()
    {
        if (ImportHash is not null)
        {
            throw new DomainException("Eine importierte Buchung kann nicht vorgemerkt werden.");
        }
        IsPending = true;
    }

    /// <summary>Von Hand als gebucht bestätigen, z. B. eine Barzahlung, die in keinem Kontoauszug auftaucht.</summary>
    public void ConfirmBooked() => IsPending = false;

    /// <summary>
    /// Die Bank hat die Vormerkung gebucht: Datum, Betrag, Texte und Herkunft kommen aus der Bankbuchung;
    /// Kategorie, Aufteilung, Notiz und Tags bleiben. Leere Texte der Bank überschreiben keine erfassten.
    /// Liefert den bisherigen Stand für <see cref="RestorePending"/>.
    /// </summary>
    public PendingSnapshot MarkBooked(BankBooking booking)
    {
        if (!IsPending)
        {
            throw new DomainException("Die Buchung ist nicht vorgemerkt.");
        }

        var snapshot = new PendingSnapshot(BookingDate, ValueDate, Amount, Counterparty, CounterpartyIban, Purpose, BookingText, Kind,
            Splits.OrderBy(s => s.Id).Select(s => new SplitLine(s.Amount, s.CategoryId, s.Note)).ToList());
        BookingDate = booking.BookingDate;
        ValueDate = booking.ValueDate;
        Counterparty = TextOrCurrent(booking.Counterparty, Counterparty);
        CounterpartyIban = booking.CounterpartyIban ?? CounterpartyIban;
        Purpose = TextOrCurrent(booking.Purpose, Purpose);
        BookingText = booking.BookingText ?? BookingText;
        ImportHash = booking.ImportHash;
        ImportBatch = booking.Batch;
        ApplyBookedAmount(booking.Amount);
        IsPending = false;
        return snapshot;
    }

    /// <summary>Macht eine gebuchte Vormerkung wieder zur Vormerkung (Import rückgängig) – ohne Bankbezug.</summary>
    public void RestorePending(PendingSnapshot snapshot)
    {
        BookingDate = snapshot.BookingDate;
        ValueDate = snapshot.ValueDate;
        Counterparty = snapshot.Counterparty;
        CounterpartyIban = snapshot.CounterpartyIban;
        Purpose = snapshot.Purpose;
        BookingText = snapshot.BookingText;
        Kind = snapshot.Kind;
        SetAmountAndSplits(snapshot.Amount, snapshot.Splits.ToList());
        ImportHash = null;
        ImportBatch = null;
        ImportBatchId = null;
        IsPending = true;
    }

    private static string TextOrCurrent(string? text, string current) => string.IsNullOrWhiteSpace(text) ? current : text;

    /// <summary>
    /// Eine abweichende Summe der Bank (Trinkgeld, Tankstelle, Fremdwährung) wird bei einer Aufteilung nicht still
    /// auf die Zeilen verteilt, sondern als eigene Zeile ohne Kategorie angehängt.
    /// </summary>
    private void ApplyBookedAmount(decimal amount)
    {
        if (amount == Amount)
        {
            return;
        }
        if (!IsSplit)
        {
            var single = Splits.FirstOrDefault();
            SetAmountAndSplits(amount, [new SplitLine(amount, single?.CategoryId, single?.Note)]);
            return;
        }

        var lines = Splits.OrderBy(s => s.Id)
            .Select(s => new SplitLine(s.Amount, s.CategoryId, s.Note))
            .Append(new SplitLine(amount - Amount, null, PendingDeviationNote))
            .ToList();
        SetAmountAndSplits(amount, lines);
    }

    public const string PendingDeviationNote = "Abweichung zur Vormerkung";

    private static void EnsureSplitsMatch(decimal amount, IReadOnlyCollection<SplitLine> lines)
    {
        if (lines.Count == 0)
        {
            throw new DomainException("Eine Buchung braucht mindestens eine Aufteilungszeile.");
        }

        var sum = lines.Sum(l => l.Amount);
        if (sum != amount)
        {
            throw new DomainException($"Die Aufteilung ergibt {sum:N2} statt {amount:N2}.");
        }
    }

    private void ReplaceSplits(IReadOnlyCollection<SplitLine> lines)
    {
        // Bestehende Zeilen wiederverwenden, damit EF Core sie aktualisiert statt löscht und neu anlegt.
        var existing = Splits.OrderBy(s => s.Id).ToList();
        var index = 0;
        foreach (var line in lines)
        {
            var split = index < existing.Count ? existing[index] : new TransactionSplit();
            split.Amount = line.Amount;
            split.CategoryId = line.CategoryId;
            split.Note = string.IsNullOrWhiteSpace(line.Note) ? null : line.Note.Trim();
            if (index >= existing.Count)
            {
                Splits.Add(split);
            }
            index++;
        }

        foreach (var obsolete in existing.Skip(lines.Count))
        {
            Splits.Remove(obsolete);
        }
    }
}
