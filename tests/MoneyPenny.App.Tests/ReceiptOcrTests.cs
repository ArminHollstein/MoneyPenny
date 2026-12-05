using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MoneyPenny.App.Infrastructure.Receipts;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using MoneyPenny.Import.Receipts;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;
using Windows.Media.Ocr;

namespace MoneyPenny.App.Tests;

/// <summary>
/// Echte Windows-Texterkennung mit synthetischen Bons (erfundene Werte). Ohne deutsche OCR in Windows werden die Tests
/// übersprungen. Geprüft wird nur, was die Vorverarbeitung leisten muss: Zeilen, Spalten, Drehung, Schräglage, PDF ohne Text.
/// </summary>
public class ReceiptOcrTests
{
    private static readonly string[] Receipt = ["MUSTERLADEN", "Milch|1,09", "Bananen|2,38", "SUMME|3,47"];

    private static readonly ReceiptTextReader Reader = new(new PdfReceiptTextReader(), new WindowsOcrReader());

    private static void SkipWithoutGermanOcr() =>
        Assert.SkipUnless(OcrEngine.IsLanguageSupported(new Windows.Globalization.Language("de-DE")),
            "Deutsche Texterkennung ist in Windows nicht installiert.");

    [Theory]
    [InlineData(30, 6809u, new[] { 0.75, 0.9, 1.2, 1.4 })]   // gut lesbar: kleiner und größer
    [InlineData(30, 8000u, new[] { 0.75, 0.9, 1.2 })]        // 1,4 wäre über der Größengrenze
    [InlineData(16, 2000u, new[] { 2, 1.5, 2.5 })]           // klein: Zielhöhe zuerst, dann die festen Faktoren
    [InlineData(0, 2000u, new double[0])]                    // nichts erkannt
    public void VariantScales_DependOnTextHeight_AndStayWithinTheLimit(double textHeight, uint longestSide, double[] expected)
    {
        Assert.Equal(expected, WindowsOcrReader.VariantScales(textHeight, longestSide, 10000).Select(s => Math.Round(s, 3)));
    }

    [Fact]
    public async Task Photo_IsReadLineByLine_WithPriceColumn()
    {
        SkipWithoutGermanOcr();

        var text = await Reader.ReadAsync(ReceiptImage.Png(Receipt));

        Assert.Equal(ReceiptTextSource.Ocr, text.Source);
        AssertReceipt(text);
    }

    [Fact]
    public async Task SkewedPhoto_StillKeepsArticleAndPriceInOneLine()
    {
        SkipWithoutGermanOcr();

        AssertReceipt(await Reader.ReadAsync(ReceiptImage.Png(Receipt, angle: 3)));
    }

    [Fact]
    public async Task PhotoLyingSideways_IsTurnedByExifOrientation()
    {
        SkipWithoutGermanOcr();

        AssertReceipt(await Reader.ReadAsync(ReceiptImage.JpegStoredSideways(Receipt)));
    }

    [Fact]
    public async Task PdfWithoutText_IsReadByOcr()
    {
        SkipWithoutGermanOcr();
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        var png = ReceiptImage.Png(Receipt);
        // In der Größe eingebettet, die beim Rendern mit 300 dpi wieder etwa die Originalpixel ergibt – wie bei einem echten Scan.
        var (width, height) = ReceiptImage.SizeInPoints(png, dpi: 300);
        page.AddPng(png, new UglyToad.PdfPig.Core.PdfRectangle(50, 800 - height, 50 + width, 800));

        var text = await Reader.ReadAsync(builder.Build());

        Assert.Equal(ReceiptTextSource.Ocr, text.Source);
        AssertReceipt(text);
    }

    [Fact]
    public async Task Photo_ToDraft_ItemsAddUpToTheTotal()
    {
        SkipWithoutGermanOcr();

        var draft = new ReceiptParser().Parse(await Reader.ReadAsync(ReceiptImage.Png([.. Receipt, "28.11.2026 14:23"])));

        Assert.Equal([("Milch", 1.09m), ("Bananen", 2.38m)], draft.Items.Select(i => (i.Text, i.Amount)));
        Assert.Equal((3.47m, new DateOnly(2026, 11, 28)), (draft.Total!.Value, draft.PurchaseDate!.Value));
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public async Task Variants_InOtherSizes_ForSmallAndLargeText()
    {
        SkipWithoutGermanOcr();
        var ocr = new WindowsOcrReader();

        var large = await ocr.ReadImageVariantsAsync(ReceiptImage.Png(Receipt), ReceiptFileKind.Png);
        var small = await ocr.ReadImageVariantsAsync(ReceiptImage.Png(Receipt, fontSize: 14), ReceiptFileKind.Png);

        Assert.Equal(5, large.Count);
        Assert.True(small.Count >= 3, $"{small.Count} Lesarten");
    }

    [Fact]
    public async Task UnknownFile_ReportsDomainError()
    {
        await Assert.ThrowsAsync<DomainException>(() => Reader.ReadAsync("Hallo"u8.ToArray()));
    }

    [Fact]
    public async Task DamagedImage_ReportsDomainError()
    {
        await Assert.ThrowsAsync<DomainException>(() => Reader.ReadAsync([0xFF, 0xD8, 0xFF, 0x00, 0x01]));
    }

    private static void AssertReceipt(ReceiptText text)
    {
        var lines = text.Lines.Select(l => l.Trim()).ToList();
        Assert.Contains(lines, l => l.Contains("MUSTERLADEN", StringComparison.OrdinalIgnoreCase));
        foreach (var (name, price) in new[] { ("Milch", "1,09"), ("Bananen", "2,38"), ("SUMME", "3,47") })
        {
            var line = Assert.Single(lines, l => l.Contains(name, StringComparison.OrdinalIgnoreCase));
            Assert.True(line.EndsWith(TextLineBuilder.ColumnGap + price), $"„{name} … {price}“ fehlt in: {string.Join(" | ", lines)}");
        }
    }
}

/// <summary>Ablage des Bon-Bilds: gedreht, verkleinert, als JPEG; PDFs unverändert.</summary>
public class ReceiptImagePreparerTests
{
    private static readonly WindowsReceiptImagePreparer Preparer = new();

    [Fact]
    public async Task LargePhoto_IsShrunkToMaxLongSide_AsJpeg()
    {
        var png = ReceiptImage.Png([.. Enumerable.Range(1, 60).Select(i => $"Zeile {i}|{i},00")]);

        var prepared = await Preparer.PrepareAsync(png);

        Assert.Equal("image/jpeg", prepared.MediaType);
        Assert.Equal(ReceiptFileKind.Jpeg, ReceiptFileType.Detect(prepared.Data));
        var (width, height) = ReceiptImage.PixelSize(prepared.Data);
        Assert.Equal(WindowsReceiptImagePreparer.MaxLongSide, (uint)Math.Max(width, height));
    }

    [Fact]
    public async Task SidewaysPhoto_IsStoredUpright()
    {
        var prepared = await Preparer.PrepareAsync(ReceiptImage.JpegStoredSideways(["A|1,00", "B|2,00"]));

        var (width, height) = ReceiptImage.PixelSize(prepared.Data);

        Assert.True(width > height, $"{width}x{height}");
    }

    [Fact]
    public async Task Pdf_IsKeptUnchanged_AndUnknownFilesAreRejected()
    {
        var pdf = "%PDF-1.7 Beispiel"u8.ToArray();

        var prepared = await Preparer.PrepareAsync(pdf);

        Assert.Equal(("application/pdf", pdf), (prepared.MediaType, prepared.Data));
        await Assert.ThrowsAsync<DomainException>(() => Preparer.PrepareAsync("Hallo"u8.ToArray()));
    }
}

/// <summary>
/// Rendert einen Bon als Bild: Artikel links, Preis rechtsbündig (Trenner „|“ in der Vorlage), in einer Festbreitenschrift wie
/// auf Kassenbons. Die Schrift beeinflusst die Lesegenauigkeit der OCR stark (Consolas: „1,e9“), nicht aber die Zeilenbildung.
/// </summary>
internal static class ReceiptImage
{
    private const int Width = 700, LineHeight = 60, Margin = 40;

    public static (int Width, int Height) PixelSize(byte[] image)
    {
        var frame = BitmapDecoder.Create(new MemoryStream(image), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        return (frame.PixelWidth, frame.PixelHeight);
    }

    public static (double Width, double Height) SizeInPoints(byte[] png, double dpi)
    {
        var frame = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        return (frame.PixelWidth * 72 / dpi, frame.PixelHeight * 72 / dpi);
    }

    public static byte[] Png(string[] lines, double angle = 0, double fontSize = 36) =>
        OnStaThread(() => Encode(new PngBitmapEncoder(), Render(lines, angle, fontSize)));

    /// <summary>Gespeichert um 90° gegen den Uhrzeigersinn gedreht, mit EXIF „um 90° im Uhrzeigersinn drehen“ – wie Handyfotos.</summary>
    public static byte[] JpegStoredSideways(string[] lines) => OnStaThread(() =>
    {
        var sideways = new TransformedBitmap(Render(lines, 0, 36), new RotateTransform(270));
        var metadata = new BitmapMetadata("jpg");
        metadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
        var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
        encoder.Frames.Add(BitmapFrame.Create(sideways, null, metadata, null));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    });

    private static BitmapSource Render(string[] lines, double angle, double fontSize)
    {
        var lineHeight = LineHeight * fontSize / 36;
        var height = (int)(Margin * 2 + lines.Length * lineHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, Width, height));
            dc.PushTransform(new RotateTransform(angle, Width / 2.0, height / 2.0));
            for (var i = 0; i < lines.Length; i++)
            {
                var parts = lines[i].Split('|');
                var y = Margin + i * lineHeight;
                dc.DrawText(Text(parts[0], fontSize), new Point(Margin, y));
                if (parts.Length > 1)
                {
                    var price = Text(parts[1], fontSize);
                    dc.DrawText(price, new Point(Width - Margin - price.Width, y));
                }
            }
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(Width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    private static FormattedText Text(string text, double fontSize) =>
        new(text, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, new Typeface("Courier New"), fontSize, Brushes.Black, 1.0);

    private static byte[] Encode(BitmapEncoder encoder, BitmapSource source)
    {
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>WPF-Rendering braucht einen STA-Thread; xUnit führt Tests im Thread-Pool aus.</summary>
    private static T OnStaThread<T>(Func<T> render)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = render();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return error is null ? result : throw error;
    }
}
