namespace MoneyPenny.Domain.Banking;

/// <summary>Stand eines Vorsorgevertrags laut Standmitteilung des Anbieters.</summary>
public readonly record struct PensionStatement(DateOnly Date, decimal Value);

/// <summary>Wertentwicklung zu einer Standmitteilung: Differenz zwischen mitgeteiltem und bisher bekanntem Stand.</summary>
public readonly record struct PensionValuation(DateOnly Date, decimal Amount);

/// <summary>
/// Leitet aus den Standmitteilungen eines Vorsorgevertrags die Wertentwicklungen ab. Der Stand zwischen zwei Mitteilungen ist
/// der letzte mitgeteilte Wert plus die seitdem gezahlten Beiträge; zum Tag einer Mitteilung kommt die Differenz als
/// Wertentwicklung dazu (Erträge, Zulagen, Beiträge des Arbeitgebers, Kosten).
/// Die Wertentwicklungen werden immer vollständig neu berechnet – so stimmen sie auch, wenn später eine ältere Mitteilung
/// nachgetragen oder ein Beitrag vor einem Stichtag ergänzt wird.
/// </summary>
public static class PensionStatements
{
    /// <param name="account">Vertragskonto mit Anfangsstand und -datum.</param>
    /// <param name="otherEntries">Alle Buchungen des Kontos außer den bisherigen Wertentwicklungen.</param>
    /// <param name="statements">Standmitteilungen, je Tag höchstens eine.</param>
    public static IReadOnlyList<PensionValuation> Valuations(Account account, IEnumerable<BalanceEntry> otherEntries,
        IEnumerable<PensionStatement> statements)
    {
        var entries = otherEntries.ToList();
        var valuations = new List<PensionValuation>();
        foreach (var statement in statements.OrderBy(s => s.Date))
        {
            // Vormerkungen zählen wie beim Abgleich mit dem Kontoauszug nicht: Der Anbieter kennt sie noch nicht.
            var known = BalanceCalculator.BalanceAt(account,
                entries.Concat(valuations.Select(v => new BalanceEntry(0, v.Date, v.Amount))), statement.Date, includePending: false);
            var amount = statement.Value - known;
            if (amount != 0)
            {
                valuations.Add(new PensionValuation(statement.Date, amount));
            }
        }
        return valuations;
    }
}
