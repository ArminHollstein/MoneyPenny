namespace MoneyPenny.Application.Receipts;

public enum ReceiptFileKind
{
    Unknown,
    Pdf,
    Jpeg,
    Png,

    /// <summary>HEIC/HEIF, das Standardformat von iPhone-Fotos.</summary>
    Heic,
}

/// <summary>Erkennt Bon-Dateien am Inhalt statt an der Endung – Fotos vom Handy heißen oft anders, als sie sind.</summary>
public static class ReceiptFileType
{
    private static readonly string[] HeifBrands = ["heic", "heix", "heim", "heis", "hevc", "hevx", "mif1", "msf1"];

    public static ReceiptFileKind Detect(ReadOnlySpan<byte> content) => content switch
    {
        [0x25, 0x50, 0x44, 0x46, ..] => ReceiptFileKind.Pdf, // %PDF
        [0xFF, 0xD8, 0xFF, ..] => ReceiptFileKind.Jpeg,
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => ReceiptFileKind.Png,
        _ when IsHeif(content) => ReceiptFileKind.Heic,
        _ => ReceiptFileKind.Unknown,
    };

    public static string MediaTypeOf(ReceiptFileKind kind) => kind switch
    {
        ReceiptFileKind.Pdf => "application/pdf",
        ReceiptFileKind.Jpeg => "image/jpeg",
        ReceiptFileKind.Png => "image/png",
        ReceiptFileKind.Heic => "image/heic",
        _ => "application/octet-stream",
    };

    /// <summary>ISO-Mediendatei: ab Byte 4 „ftyp“, danach die Marke (z. B. „heic“).</summary>
    private static bool IsHeif(ReadOnlySpan<byte> content) =>
        content.Length >= 12
        && content[4..8].SequenceEqual("ftyp"u8)
        && HeifBrands.Contains(System.Text.Encoding.ASCII.GetString(content[8..12]));
}
