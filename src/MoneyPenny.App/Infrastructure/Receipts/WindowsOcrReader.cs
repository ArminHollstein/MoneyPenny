using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using Windows.Data.Pdf;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>
/// Texterkennung mit der in Windows eingebauten OCR (offline, Deutsch). Fotos werden nach ihren EXIF-Daten gedreht und auf
/// die Größengrenze der OCR verkleinert; PDFs ohne Text werden seitenweise als Bild gerendert. Die Zeilen bildet
/// <see cref="TextLineBuilder"/> aus der Lage der Wörter, die die OCR schon um den Textwinkel gerade rechnet.
/// </summary>
internal sealed class WindowsOcrReader
{
    private const string German = "de-DE";

    /// <summary>Auflösung, in der eine PDF-Seite für die OCR gerendert wird – übliche Scan-Auflösung, Bonschrift ist klein.</summary>
    private const double PdfRenderDpi = 300;

    /// <summary>Seitengröße von <see cref="PdfPage.Size"/> ist in geräteunabhängigen Pixeln (96 je Zoll).</summary>
    private const double DipsPerInch = 96;

    /// <summary>Unter dieser Schrifthöhe (Pixel) liest die OCR unsicher – dann ein zweiter Durchgang mit vergrößertem Bild.</summary>
    private const double MinTextHeight = 24;

    /// <summary>Schrifthöhe, auf die vergrößert wird; ein Handyscan mit 150 dpi hat Bonschrift von etwa 17 Pixeln.</summary>
    private const double TargetTextHeight = 32;

    private const double MaxUpscale = 3;

    public async Task<ReceiptText> ReadImageAsync(byte[] content, ReceiptFileKind kind, CancellationToken ct = default)
    {
        var engine = CreateEngine();
        using var stream = await WindowsImaging.ToStreamAsync(content);
        var decoder = await WindowsImaging.CreateDecoderAsync(stream, kind);
        return new ReceiptText(await RecognizeScaledAsync(engine, decoder, kind, ct), ReceiptTextSource.Ocr);
    }

    /// <summary>Faktoren, in denen kleine Schrift zusätzlich gelesen wird; am echten Bon traf mal der eine, mal der andere.</summary>
    private static readonly double[] SmallTextFactors = [1.5, 2, 2.5];

    /// <summary>
    /// Faktoren für gut lesbare Schrift: Auch dort verschluckt die OCR je Größe andere Ziffern (Lidl-App-Bon: „1,“ statt „1,17“),
    /// die Lesarten werden danach zeilenweise zusammengeführt.
    /// </summary>
    private static readonly double[] LargeTextFactors = [0.75, 0.9, 1.2, 1.4];

    /// <summary>
    /// Lesart in Originalgröße und weitere in anderen Größen (<see cref="VariantScales"/>) – nur angefragt, wenn die erste Lesart
    /// nicht aufgeht.
    /// </summary>
    public async Task<IReadOnlyList<ReceiptText>> ReadImageVariantsAsync(byte[] content, ReceiptFileKind kind, CancellationToken ct = default)
    {
        var engine = CreateEngine();
        using var stream = await WindowsImaging.ToStreamAsync(content);
        var decoder = await WindowsImaging.CreateDecoderAsync(stream, kind);
        var fit = Math.Min(1.0, OcrEngine.MaxImageDimension / (double)WindowsImaging.LongestSide(decoder));
        var first = await RecognizeAsync(engine, decoder, fit, kind, ct);
        var result = new List<ReceiptText> { new(first.Lines, ReceiptTextSource.Ocr) };
        foreach (var scale in VariantScales(first.TextHeight, WindowsImaging.LongestSide(decoder), OcrEngine.MaxImageDimension))
        {
            result.Add(new ReceiptText((await RecognizeAsync(engine, decoder, scale, kind, ct)).Lines, ReceiptTextSource.Ocr));
        }
        return result;
    }

    /// <summary>
    /// Bildgrößen für weitere Lesarten, ohne die schon gelesene (<c>fit</c>) und innerhalb der Größengrenze der OCR. Kleine Schrift:
    /// vergrößert auf die Zielhöhe und um <see cref="SmallTextFactors"/>; gut lesbare: <see cref="LargeTextFactors"/>.
    /// </summary>
    internal static IReadOnlyList<double> VariantScales(double textHeight, uint longestSide, uint maxDimension)
    {
        if (textHeight <= 0)
        {
            return [];
        }
        var fit = Math.Min(1.0, maxDimension / (double)longestSide);
        var scales = textHeight < MinTextHeight
            ? SmallTextFactors.Select(f => fit * f).Prepend(UpscaleFor(textHeight, longestSide, maxDimension, fit) ?? fit)
            : LargeTextFactors.Select(f => fit * f);
        return scales.Where(s => Math.Abs(s - fit) > 0.01 && longestSide * s <= maxDimension).Distinct().ToList();
    }

    public async Task<ReceiptText> ReadPdfPagesAsync(byte[] content, CancellationToken ct = default)
    {
        var engine = CreateEngine();
        using var stream = await WindowsImaging.ToStreamAsync(content);
        var document = await LoadPdfAsync(stream);
        var lines = new List<string>();
        for (uint index = 0; index < document.PageCount; index++)
        {
            ct.ThrowIfCancellationRequested();
            using var page = document.GetPage(index);
            using var rendered = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(rendered, new PdfPageRenderOptions { DestinationWidth = RenderWidthOf(page) });
            rendered.Seek(0);
            var decoder = await WindowsImaging.CreateDecoderAsync(rendered, ReceiptFileKind.Png);
            lines.AddRange(await RecognizeScaledAsync(engine, decoder, ReceiptFileKind.Png, ct));
        }
        return new ReceiptText(lines, ReceiptTextSource.Ocr);
    }

    private static uint RenderWidthOf(PdfPage page)
    {
        var width = page.Size.Width / DipsPerInch * PdfRenderDpi;
        var longest = Math.Max(page.Size.Width, page.Size.Height) / DipsPerInch * PdfRenderDpi;
        var scale = Math.Min(1.0, OcrEngine.MaxImageDimension / longest);
        return (uint)Math.Max(1, Math.Round(width * scale));
    }

    private static OcrEngine CreateEngine()
    {
        var german = new Language(German);
        var engine = OcrEngine.IsLanguageSupported(german)
            ? OcrEngine.TryCreateFromLanguage(german)
            : OcrEngine.TryCreateFromUserProfileLanguages();
        return engine ?? throw new DomainException(
            "Für die Texterkennung fehlt in Windows die Sprache Deutsch mit „Optische Zeichenerkennung“ "
            + "(Einstellungen › Zeit und Sprache › Sprache und Region).");
    }

    /// <summary>Erster Durchgang in Originalgröße; ist die Schrift klein, ein zweiter mit vergrößertem Bild, der dann gilt.</summary>
    private static async Task<IReadOnlyList<string>> RecognizeScaledAsync(OcrEngine engine, BitmapDecoder decoder, ReceiptFileKind kind,
        CancellationToken ct)
    {
        var fit = Math.Min(1.0, OcrEngine.MaxImageDimension / (double)WindowsImaging.LongestSide(decoder));
        var first = await RecognizeAsync(engine, decoder, fit, kind, ct);
        return UpscaleFor(first.TextHeight, WindowsImaging.LongestSide(decoder), OcrEngine.MaxImageDimension, fit) is { } upscaled
            ? (await RecognizeAsync(engine, decoder, upscaled, kind, ct)).Lines
            : first.Lines;
    }

    /// <summary>Vergrößerung auf <see cref="TargetTextHeight"/>, höchstens dreifach und innerhalb der Größengrenze der OCR.</summary>
    private static double? UpscaleFor(double textHeight, uint longestSide, uint maxDimension, double fit)
    {
        if (textHeight is <= 0 or >= MinTextHeight)
        {
            return null;
        }
        var scale = Math.Min(fit * Math.Min(MaxUpscale, TargetTextHeight / textHeight), maxDimension / (double)longestSide);
        return scale / fit >= 1.2 ? scale : null;
    }

    private static async Task<(IReadOnlyList<string> Lines, double TextHeight)> RecognizeAsync(OcrEngine engine, BitmapDecoder decoder,
        double scale, ReceiptFileKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var bitmap = await WindowsImaging.DecodeAsync(decoder, scale, kind);
        var result = await engine.RecognizeAsync(bitmap);
        var groups = result.Lines.Select(l => (IReadOnlyList<PositionedWord>)l.Words.Select(ToPositioned).ToList()).ToList();
        var heights = groups.SelectMany(g => g).Select(w => w.Height).Order().ToList();
        // Die Windows-OCR liefert die Wortlagen schon um den erkannten Textwinkel (result.TextAngle) gerade gerechnet;
        // geschätzt wird nur eine verbleibende Neigung.
        return (TextLineBuilder.Build(groups.SelectMany(g => g), TextLineBuilder.EstimateSlope(groups)),
            heights.Count == 0 ? 0 : heights[heights.Count / 2]);
    }

    private static PositionedWord ToPositioned(OcrWord word) =>
        new(word.Text, word.BoundingRect.X, word.BoundingRect.Y, word.BoundingRect.Width, word.BoundingRect.Height);

    private static async Task<PdfDocument> LoadPdfAsync(IRandomAccessStream stream)
    {
        try
        {
            return await PdfDocument.LoadFromStreamAsync(stream);
        }
        catch (Exception)
        {
            throw new DomainException("Das PDF lässt sich nicht lesen – ist es beschädigt oder mit einem Passwort geschützt?");
        }
    }
}
