namespace MoneyPenny.Domain.Importing;

/// <summary>Zeile eines Kontoauszugs mit dem Saldo nach der Buchung, in Dateireihenfolge.</summary>
public readonly record struct BalanceRow(DateOnly BookingDate, decimal Amount, decimal Balance);

public readonly record struct DatedBalance(DateOnly Date, decimal Balance);

/// <summary>
/// Leitet aus der Saldospalte eines Auszugs den Endsaldo (für den Abgleich) und den Saldo vor der ersten Buchung
/// (als Anfangssaldo eines neuen Kontos) ab. Die Sortierung der Datei wird an den Salden selbst erkannt,
/// weil Banken auf- oder absteigend exportieren und Buchungen eines Tages kein eindeutiges Datum zur Ordnung haben.
/// </summary>
public static class StatementBalances
{
    public static (DatedBalance Closing, DatedBalance Opening)? Analyze(IReadOnlyList<BalanceRow> rows)
    {
        if (rows.Count == 0)
        {
            return null;
        }

        var chronological = Chronological(rows);
        var first = chronological[0];
        var last = chronological[^1];
        return (new DatedBalance(last.BookingDate, last.Balance), new DatedBalance(first.BookingDate, first.Balance - first.Amount));
    }

    /// <summary>Saldo laut Datei am Ende des Tages vor <paramref name="date"/>; <c>null</c>, wenn die Datei erst ab diesem Tag beginnt.</summary>
    public static decimal? BalanceBefore(IReadOnlyList<BalanceRow> rows, DateOnly date)
    {
        if (rows.Count == 0)
        {
            return null;
        }
        var chronological = Chronological(rows);
        return chronological[0].BookingDate >= date ? null : chronological.Last(r => r.BookingDate < date).Balance;
    }

    private static List<BalanceRow> Chronological(IReadOnlyList<BalanceRow> rows) =>
        IsDescending(rows) ? rows.Reverse().ToList() : rows.ToList();

    private static bool IsDescending(IReadOnlyList<BalanceRow> rows)
    {
        if (rows.Count < 2)
        {
            return false;
        }

        // Aufsteigend: Saldo[i] = Saldo[i-1] + Betrag[i]; absteigend: Saldo[i] = Saldo[i+1] + Betrag[i].
        int ascendingHits = 0, descendingHits = 0;
        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i].Balance == rows[i - 1].Balance + rows[i].Amount) ascendingHits++;
            if (rows[i - 1].Balance == rows[i].Balance + rows[i - 1].Amount) descendingHits++;
        }
        if (ascendingHits != descendingHits)
        {
            return descendingHits > ascendingHits;
        }
        return rows[0].BookingDate > rows[^1].BookingDate;
    }
}
