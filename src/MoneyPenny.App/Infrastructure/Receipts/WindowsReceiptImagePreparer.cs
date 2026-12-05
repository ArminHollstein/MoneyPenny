using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>
/// Legt Fotos platzsparend ab: nach EXIF gedreht, lange Kante höchstens <see cref="MaxLongSide"/> Pixel, als JPEG – auch HEIC,
/// damit das Bild überall angezeigt werden kann. PDFs bleiben unverändert. Die Datenbank ist verschlüsselt, das Bild mit ihr.
/// </summary>
internal sealed class WindowsReceiptImagePreparer : IReceiptImagePreparer
{
    /// <summary>Reicht, um Bonschrift am Bildschirm zu lesen; ein 12-MP-Handyfoto schrumpft so auf etwa ein Viertel.</summary>
    public const uint MaxLongSide = 2500;

    private const float JpegQuality = 0.85f;

    public async Task<PreparedImage> PrepareAsync(byte[] content, CancellationToken ct = default)
    {
        var kind = ReceiptFileType.Detect(content);
        if (kind == ReceiptFileKind.Pdf)
        {
            return new PreparedImage(content, ReceiptFileType.MediaTypeOf(kind));
        }
        if (kind == ReceiptFileKind.Unknown)
        {
            throw new DomainException("Unbekanntes Dateiformat – Kassenbons bitte als JPG, PNG, HEIC oder PDF.");
        }

        using var input = await WindowsImaging.ToStreamAsync(content);
        var decoder = await WindowsImaging.CreateDecoderAsync(input, kind);
        var scale = Math.Min(1.0, MaxLongSide / (double)WindowsImaging.LongestSide(decoder));
        using var bitmap = await WindowsImaging.DecodeAsync(decoder, scale, kind, BitmapAlphaMode.Ignore);
        ct.ThrowIfCancellationRequested();

        using var output = new InMemoryRandomAccessStream();
        var options = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(JpegQuality, PropertyType.Single) };
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output, options);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        return new PreparedImage(await WindowsImaging.ToBytesAsync(output), ReceiptFileType.MediaTypeOf(ReceiptFileKind.Jpeg));
    }
}
