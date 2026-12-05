using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MoneyPenny.Import.Pdf;

/// <summary>
/// Liest den Text eines PDFs als Zeilen: Wörter mit (nahezu) gleicher Grundlinie werden von links nach rechts
/// zusammengesetzt. So stehen Beschriftung und Wert einer Tabellenzeile in derselben Zeile ("Kurs EUR 42,2199"),
/// unabhängig von der internen Reihenfolge im PDF.
/// </summary>
internal static class PdfTextExtractor
{
    /// <summary>Wörter, deren Grundlinien höchstens so weit auseinanderliegen, gehören zur selben Zeile (in Punkt).</summary>
    private const double LineTolerance = 3;

    public static IReadOnlyList<string> ExtractLines(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return document.GetPages().SelectMany(LinesOf).ToList();
    }

    internal static IEnumerable<string> LinesOf(Page page) =>
        WordLinesOf(page).Select(line => string.Join(' ', line.Select(w => w.Text)));

    /// <summary>Die Wörter jeder Zeile von links nach rechts – für Auswertungen, die Spaltenpositionen brauchen.</summary>
    internal static IEnumerable<IReadOnlyList<Word>> WordLinesOf(Page page)
    {
        // Senkrechte Randtexte (Belegkennungen) sind keine Belegdaten.
        var words = page.GetWords()
            .Where(w => w.TextOrientation == TextOrientation.Horizontal && !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(w => w.BoundingBox.Bottom);

        var lines = new List<List<Word>>();
        foreach (var word in words)
        {
            if (lines.Count == 0 || Math.Abs(lines[^1][0].BoundingBox.Bottom - word.BoundingBox.Bottom) > LineTolerance)
            {
                lines.Add([]);
            }
            lines[^1].Add(word);
        }
        return lines.Select(line => (IReadOnlyList<Word>)line.OrderBy(w => w.BoundingBox.Left).ToList());
    }
}
