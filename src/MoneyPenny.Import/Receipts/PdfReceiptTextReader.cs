using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MoneyPenny.Import.Receipts;

/// <summary>
/// Liest den Text eines Bon-PDFs mit Textebene (digitaler Bon, Scanner-App mit Texterkennung) – ohne OCR. Ein PDF ohne Text
/// (nur ein eingebettetes Foto) liefert leeren Text; dann ist die Texterkennung dran.
/// </summary>
public sealed class PdfReceiptTextReader
{
    public ReceiptText Read(byte[] content)
    {
        try
        {
            using var document = PdfDocument.Open(content);
            var words = new List<PositionedWord>();
            var offset = 0.0;
            foreach (var page in document.GetPages())
            {
                words.AddRange(WordsOf(page, offset));
                offset += page.Height;
            }
            return new ReceiptText(TextLineBuilder.Build(words), ReceiptTextSource.PdfText);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            throw new DomainException("Das PDF lässt sich nicht lesen – ist es beschädigt oder mit einem Passwort geschützt?");
        }
    }

    /// <summary>
    /// Das Foto eines PDFs, das nur aus einem eingebetteten JPEG besteht (Scan einer Handy-App) – so liest die Texterkennung es in
    /// Originalauflösung statt einer neu gerenderten Seite. <c>null</c> bei mehreren Seiten oder Bildern oder einem anderen Bildformat.
    /// </summary>
    public byte[]? SinglePagePhoto(byte[] content)
    {
        try
        {
            using var document = PdfDocument.Open(content);
            if (document.NumberOfPages != 1 || document.GetPage(1).GetImages().ToList() is not [var image])
            {
                return null;
            }
            var raw = image.RawBytes.ToArray();
            return ReceiptFileType.Detect(raw) == ReceiptFileKind.Jpeg ? raw : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>PDF zählt von unten; die Seiten werden untereinander gelegt, damit die Zeilen über Seiten hinweg in Reihenfolge bleiben.</summary>
    private static IEnumerable<PositionedWord> WordsOf(Page page, double offset) =>
        page.GetWords()
            .Where(w => w.TextOrientation == TextOrientation.Horizontal && !string.IsNullOrWhiteSpace(w.Text))
            .Select(w => new PositionedWord(w.Text, w.BoundingBox.Left, offset + page.Height - w.BoundingBox.Top,
                w.BoundingBox.Width, w.BoundingBox.Height));
}
