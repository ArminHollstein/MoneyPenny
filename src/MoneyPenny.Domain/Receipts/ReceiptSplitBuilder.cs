using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Receipts;

/// <summary>Eine Bonposition für die Aufteilung: Betrag wie auf dem Bon und Kategorie ihres Artikels.</summary>
public readonly record struct ReceiptLine(decimal Amount, int? CategoryId);

/// <summary>
/// Macht aus den Positionen eines Bons die Aufteilung der Bankbuchung: je Position eine Zeile, in der Reihenfolge des Bons
/// (Positionen mit 0,00 € entfallen). Der Bon zählt Einkäufe positiv, eine Ausgabe der Bank ist negativ – das Vorzeichen
/// folgt der Buchung. Weicht die Buchung vom Bon ab (Trinkgeld, nicht erkannte Zeile, Pfandbon an der Kasse verrechnet),
/// kommt die Differenz in eine letzte Zeile ohne Kategorie. Über die Reihenfolge findet der Buchungsdialog zu jeder Zeile
/// ihre Position (<see cref="MatchPositions"/>).
/// </summary>
public static class ReceiptSplitBuilder
{
    public const string DeviationNote = "Abweichung zum Kassenbon";

    public static IReadOnlyList<SplitLine> Build(IEnumerable<ReceiptLine> lines, decimal transactionAmount)
    {
        var sign = transactionAmount < 0 ? -1 : 1;
        var result = lines
            .Where(l => l.Amount != 0)
            .Select(l => new SplitLine(sign * l.Amount, l.CategoryId))
            .ToList();

        var deviation = transactionAmount - result.Sum(s => s.Amount);
        if (deviation != 0)
        {
            result.Add(result.Count == 0 ? new SplitLine(deviation, null) : new SplitLine(deviation, null, DeviationNote));
        }
        return result.Count == 0 ? [new SplitLine(transactionAmount, null)] : result;
    }

    /// <summary>
    /// Ordnet die Zeilen einer Aufteilung (in ihrer Reihenfolge) den Positionen des Bons zu, aus denen <see cref="Build"/> sie
    /// gebildet hat: je Zeile der Index der Position, <c>null</c> für die Abweichungszeile. Passt die Aufteilung nicht zum Bon –
    /// etwa eine noch je Kategorie zusammengefasste Buchung –, liefert sie <c>null</c>.
    /// </summary>
    public static IReadOnlyList<int?>? MatchPositions(IReadOnlyList<decimal> positionAmounts, IReadOnlyList<SplitLine> splits,
        decimal transactionAmount)
    {
        var sign = transactionAmount < 0 ? -1 : 1;
        var positions = positionAmounts.Index().Where(p => p.Item != 0).ToList();
        if (positions.Count == 0 || splits.Count < positions.Count || splits.Count > positions.Count + 1)
        {
            return null;
        }

        var result = new List<int?>();
        for (var i = 0; i < positions.Count; i++)
        {
            if (splits[i].Amount != sign * positions[i].Item)
            {
                return null;
            }
            result.Add(positions[i].Index);
        }
        if (splits.Count > positions.Count)
        {
            result.Add(null);
        }
        return result;
    }
}
