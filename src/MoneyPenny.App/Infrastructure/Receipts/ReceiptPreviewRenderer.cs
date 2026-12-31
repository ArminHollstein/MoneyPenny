using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MoneyPenny.Application.Receipts;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>
/// Bild des Bons für die Anzeige im Dialog und auf der Artikelseite: Fotos aufrecht gedreht (WPF beachtet EXIF nicht) und
/// verkleinert, PDFs als Bild der ersten Seite.
/// </summary>
public sealed class ReceiptPreviewRenderer(IReceiptImagePreparer images)
{
    /// <summary>Breite der gerenderten PDF-Seite – genug zum Zoomen, ohne den Dialog zu bremsen.</summary>
    private const uint PdfPreviewWidth = 1400;

    public async Task<byte[]> RenderAsync(byte[] content, CancellationToken ct = default)
    {
        if (ReceiptFileType.Detect(content) != ReceiptFileKind.Pdf)
        {
            return (await images.PrepareAsync(content, ct)).Data;
        }

        using var input = await WindowsImaging.ToStreamAsync(content);
        var document = await PdfDocument.LoadFromStreamAsync(input);
        using var page = document.GetPage(0);
        using var output = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(output, new PdfPageRenderOptions { DestinationWidth = PdfPreviewWidth });
        return await WindowsImaging.ToBytesAsync(output);
    }

    /// <summary>Wie <see cref="RenderAsync"/>, gleich als eingefrorenes WPF-Bild (darf auch von einem anderen Thread kommen).</summary>
    public async Task<ImageSource> RenderImageAsync(byte[] content, CancellationToken ct = default)
    {
        var bytes = await RenderAsync(content, ct);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(bytes);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
