namespace MoneyPenny.Domain.Banking;

/// <summary>
/// Kontostand zu beliebigen Stichtagen, auch vor dem Anfangsdatum: Dort wird vom Anfangssaldo
/// rückwärts gerechnet, sofern ältere Buchungen erfasst sind.
/// </summary>
public static class BalanceHistory
{
    /// <summary>Ab wann ein Konto im Verlauf mitzählt: Anfangsdatum oder eine frühere Buchung.</summary>
    public static DateOnly StartOf(Account account, IEnumerable<BalanceEntry> entries)
    {
        var first = entries.Select(e => e.BookingDate).DefaultIfEmpty(account.OpeningDate).Min();
        return first < account.OpeningDate ? first : account.OpeningDate;
    }

    /// <summary>Saldo am Ende von <paramref name="date"/>; vor dem Beginn des Kontos 0.</summary>
    public static decimal BalanceAt(Account account, IReadOnlyCollection<BalanceEntry> entries, DateOnly date)
    {
        if (date < StartOf(account, entries))
        {
            return 0;
        }
        if (date >= account.OpeningDate)
        {
            return BalanceCalculator.BalanceAt(account, entries, date);
        }

        // Der Anfangssaldo enthält alle Buchungen vor dem Anfangsdatum – die nach dem Stichtag werden herausgerechnet.
        return account.OpeningBalance - entries
            .Where(e => e.BookingDate > date && e.BookingDate < account.OpeningDate)
            .Sum(e => e.Amount);
    }
}
