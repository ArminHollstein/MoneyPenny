using MoneyPenny.Application.Importing;
using UglyToad.PdfPig;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>
/// Liest PDF-Kontoauszüge der ING: den monatlichen Auszug für Giro- und Extra-Konto und den jährlichen
/// Sparkonten-Auszug (VL-Sparen), der mehrere Konten enthalten kann.
/// </summary>
public sealed class IngAccountStatementReader : IPdfStatementReader
{
    /// <summary>Wörter, die rechts dieses Anteils der Seitenbreite beginnen, stehen in der Betragsspalte.</summary>
    private const double AmountColumnStart = 0.75;

    public PdfStatement? Read(byte[] content)
    {
        IReadOnlyList<IReadOnlyList<StatementLine>> pages;
        try
        {
            pages = ExtractPages(content);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // PdfPig wirft je nach Defekt unterschiedliche Ausnahmetypen.
            return null;
        }
        return Parse(pages);
    }

    internal static PdfStatement? Parse(IReadOnlyList<IReadOnlyList<StatementLine>> pages)
    {
        var lines = pages.SelectMany(p => p).ToList();
        if (!lines.Any(l => l.Text.Contains("ING-DiBa", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        return IngCheckingStatementParser.CanParse(lines) ? IngCheckingStatementParser.Parse(pages)
            : IngSavingsStatementParser.CanParse(lines) ? IngSavingsStatementParser.Parse(lines)
            : null;
    }

    private static List<IReadOnlyList<StatementLine>> ExtractPages(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return document.GetPages()
            .Select(page => (IReadOnlyList<StatementLine>)PdfTextExtractor.WordLinesOf(page)
                .Select(words => StatementLine.From(words.Select(w => (w.Text, w.BoundingBox.Left)).ToList(), page.Width * AmountColumnStart))
                .ToList())
            .ToList();
    }
}
