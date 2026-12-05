using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Application.Receipts;

/// <summary>
/// Vom Bon zum Vorschlag: Text lesen und auswerten. Geht die Summe nicht auf, kommen weitere Lesarten der eigenen
/// Texterkennung dazu (die Textebene eines Scans stammt selbst aus einer OCR und ist oft schlechter; bei kleiner Schrift
/// liest die OCR je Bildgröße anders). Zusätzlich alle Lesarten zeilenweise zusammengeführt – der beste Vorschlag gewinnt, ein
/// fehlendes Kaufdatum kommt aus einer anderen Lesart.
/// </summary>
public sealed class ReceiptRecognizer(IReceiptTextReader reader, IReceiptParser parser)
{
    /// <param name="ownProfiles">In der App angelegte Händlerformate (<see cref="IReceiptParser.Parse"/>).</param>
    public async Task<ReceiptDraft> RecognizeAsync(byte[] content, IReadOnlyList<ReceiptProfile>? ownProfiles = null,
        CancellationToken ct = default)
    {
        var firstText = await reader.ReadAsync(content, ct);
        var first = parser.Parse(firstText, ownProfiles);
        if (first.IsBalanced && !first.Items.Any(i => i.AmountFromTotal))
        {
            return first;
        }
        var variants = await reader.ReadOcrVariantsAsync(content, ct);
        var candidates = new List<ReceiptDraft> { first };
        candidates.AddRange(variants.Select(v => parser.Parse(v, ownProfiles)));
        if (variants.Count > 0)
        {
            candidates.Add(parser.ParseCombined([firstText, .. variants], ownProfiles));
        }
        var best = candidates.Aggregate((current, candidate) => Better(candidate, current) ? candidate : current);
        return best.PurchaseDate is null && candidates.FirstOrDefault(c => c.PurchaseDate is not null) is { } dated
            ? best with { PurchaseDate = dated.PurchaseDate, Warnings = best.Warnings.Where(w => w != ReceiptDraft.NoDateWarning).ToList() }
            : best;
    }

    /// <summary>
    /// Reihenfolge: Summe geht auf, weniger aus der Summe ergänzte Preise, weniger unsichere Positionen, kleinere Abweichung,
    /// mehr Positionen. Bei Gleichstand bleibt die erste Lesart.
    /// </summary>
    public static bool Better(ReceiptDraft candidate, ReceiptDraft current) => Comparer<(int, int, int, decimal, int)>.Default
        .Compare(Rank(candidate), Rank(current)) < 0;

    private static (int, int, int, decimal, int) Rank(ReceiptDraft draft) => (
        draft.IsBalanced ? 0 : 1,
        draft.Items.Count(i => i.AmountFromTotal),
        draft.Items.Count(i => i.IsUncertain),
        draft.Difference is { } difference ? Math.Abs(difference) : decimal.MaxValue,
        -draft.Items.Count);
}
