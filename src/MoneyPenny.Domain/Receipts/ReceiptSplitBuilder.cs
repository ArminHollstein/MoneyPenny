using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Receipts;

/// <summary>Eine Bonposition für die Aufteilung: Betrag wie auf dem Bon und Kategorie ihres Artikels.</summary>
public readonly record struct ReceiptLine(decimal Amount, int? CategoryId);

/// <summary>
/// Macht aus den Positionen eines Bons die Aufteilung der Bankbuchung: je Kategorie eine Zeile, größte zuerst. Der Bon zählt
/// Einkäufe positiv, eine Ausgabe der Bank ist negativ – das Vorzeichen folgt der Buchung. Weicht die Buchung vom Bon ab
/// (Trinkgeld, nicht erkannte Zeile, Pfandbon an der Kasse verrechnet), kommt die Differenz in eine Zeile ohne Kategorie.
/// </summary>
public static class ReceiptSplitBuilder
{
    public const string DeviationNote = "Abweichung zum Kassenbon";

    public static IReadOnlyList<SplitLine> Build(IEnumerable<ReceiptLine> lines, decimal transactionAmount)
    {
        var sign = transactionAmount < 0 ? -1 : 1;
        var result = lines
            .GroupBy(l => l.CategoryId)
            .Select(g => new SplitLine(sign * g.Sum(l => l.Amount), g.Key))
            .Where(s => s.Amount != 0)
            .OrderByDescending(s => Math.Abs(s.Amount))
            .ThenBy(s => s.CategoryId ?? int.MaxValue)
            .ToList();

        var deviation = transactionAmount - result.Sum(s => s.Amount);
        if (deviation != 0)
        {
            result.Add(result.Count == 0 ? new SplitLine(deviation, null) : new SplitLine(deviation, null, DeviationNote));
        }
        return result.Count == 0 ? [new SplitLine(transactionAmount, null)] : result;
    }
}
