using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Transactions;

/// <summary>Verknüpft Ab- und Zugangsbuchung einer Umbuchung zwischen eigenen Konten.</summary>
public class Transfer : Entity
{
    public int OutgoingTransactionId { get; set; }
    public Transaction? OutgoingTransaction { get; set; }
    public int IncomingTransactionId { get; set; }
    public Transaction? IncomingTransaction { get; set; }

    public static Transfer Create(Account from, Account to, DateOnly date, decimal amount, string purpose)
    {
        EnsureValid(from, to, amount);

        return new Transfer
        {
            OutgoingTransaction = Transaction.Create(from.Id, date, -amount, to.Name, purpose, kind: TransactionKind.Transfer),
            IncomingTransaction = Transaction.Create(to.Id, date, amount, from.Name, purpose, kind: TransactionKind.Transfer),
        };
    }

    /// <summary>Verknüpft zwei bereits vorhandene Buchungen (z. B. aus einem Import) als Umbuchung.</summary>
    public static Transfer Link(Transaction outgoing, Transaction incoming)
    {
        if (outgoing.AccountId == incoming.AccountId)
        {
            throw new DomainException("Eine Umbuchung verbindet zwei verschiedene Konten.");
        }
        if (outgoing.Amount >= 0 || outgoing.Amount != -incoming.Amount)
        {
            throw new DomainException("Ab- und Zugang einer Umbuchung müssen betragsgleich mit umgekehrtem Vorzeichen sein.");
        }

        foreach (var transaction in new[] { outgoing, incoming })
        {
            transaction.Kind = TransactionKind.Transfer;
            transaction.SetAmount(transaction.Amount, null);
        }
        return new Transfer { OutgoingTransaction = outgoing, IncomingTransaction = incoming };
    }

    /// <summary>
    /// Legt zu einer vorhandenen Buchung (z. B. aus einem Import) die fehlende Gegenbuchung auf einem eigenen Konto an und
    /// verknüpft beide – für Konten ohne eigenen Kontoauszug wie Sparbrief oder Festgeld. Die Gegenbuchung übernimmt Datum,
    /// Wertstellung und Verwendungszweck, Gegenseite ist das Konto der vorhandenen Buchung. Deren Bankdaten bleiben unverändert.
    /// </summary>
    public static Transfer CreateCounterpart(Transaction existing, Account own, Account target)
    {
        if (existing.AccountId != own.Id)
        {
            throw new InvalidOperationException("Die Buchung gehört nicht zum angegebenen Konto.");
        }
        EnsureValid(own, target, Math.Abs(existing.Amount));
        if (existing.Kind != TransactionKind.Regular || existing.IsPending)
        {
            throw new DomainException("Nur eine normale, gebuchte Buchung lässt sich zur Umbuchung ergänzen.");
        }

        var counterpart = Transaction.Create(target.Id, existing.BookingDate, -existing.Amount, own.Name, existing.Purpose,
            kind: TransactionKind.Transfer);
        counterpart.ValueDate = existing.ValueDate;
        return existing.Amount < 0 ? Link(existing, counterpart) : Link(counterpart, existing);
    }

    public void Update(Account from, Account to, DateOnly date, decimal amount, string purpose)
    {
        EnsureValid(from, to, amount);
        var outgoing = OutgoingTransaction ?? throw new InvalidOperationException("Abgangsbuchung nicht geladen.");
        var incoming = IncomingTransaction ?? throw new InvalidOperationException("Zugangsbuchung nicht geladen.");

        foreach (var (transaction, account, other, signedAmount) in new[] { (outgoing, from, to, -amount), (incoming, to, from, amount) })
        {
            transaction.AccountId = account.Id;
            transaction.Counterparty = other.Name;
            transaction.BookingDate = date;
            transaction.Purpose = purpose;
            transaction.SetAmount(signedAmount, null);
        }
    }

    private static void EnsureValid(Account from, Account to, decimal amount)
    {
        if (from.Id == to.Id)
        {
            throw new DomainException("Quell- und Zielkonto einer Umbuchung müssen verschieden sein.");
        }
        if (amount <= 0)
        {
            throw new DomainException("Der Betrag einer Umbuchung muss größer als 0 sein.");
        }
    }
}
