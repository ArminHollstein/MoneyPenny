using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>Gemeinsame Bausteine für Bilder über Windows-Imaging: Byte-Streams, Dekodieren mit verständlichen Fehlermeldungen.</summary>
internal static class WindowsImaging
{
    public static async Task<IRandomAccessStream> ToStreamAsync(byte[] content)
    {
        var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(content);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        return stream;
    }

    public static async Task<byte[]> ToBytesAsync(IRandomAccessStream stream)
    {
        var bytes = new byte[stream.Size];
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size);
        reader.ReadBytes(bytes);
        return bytes;
    }

    public static async Task<BitmapDecoder> CreateDecoderAsync(IRandomAccessStream stream, ReceiptFileKind kind)
    {
        try
        {
            return await BitmapDecoder.CreateAsync(stream);
        }
        catch (Exception ex)
        {
            throw Unreadable(ex, kind);
        }
    }

    /// <summary>Dreht nach EXIF (Handyfotos liegen sonst quer) und skaliert gleichmäßig um <paramref name="scale"/>.</summary>
    public static async Task<SoftwareBitmap> DecodeAsync(BitmapDecoder decoder, double scale, ReceiptFileKind kind,
        BitmapAlphaMode alpha = BitmapAlphaMode.Premultiplied)
    {
        try
        {
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
                ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, alpha, transform,
                ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        }
        catch (Exception ex)
        {
            throw Unreadable(ex, kind);
        }
    }

    public static uint LongestSide(BitmapDecoder decoder) => Math.Max(decoder.PixelWidth, decoder.PixelHeight);

    private static DomainException Unreadable(Exception ex, ReceiptFileKind kind) => ex switch
    {
        DomainException domain => domain,
        _ when kind == ReceiptFileKind.Heic => new DomainException(
            "HEIC-Fotos (iPhone) kann Windows erst mit der kostenlosen Erweiterung „HEIF-Bilderweiterungen“ aus dem Microsoft Store "
            + "lesen. Alternativ das Foto als JPG speichern oder in der Kamera „Maximale Kompatibilität“ wählen."),
        _ => new DomainException("Das Bild lässt sich nicht lesen – ist die Datei beschädigt?"),
    };
}
