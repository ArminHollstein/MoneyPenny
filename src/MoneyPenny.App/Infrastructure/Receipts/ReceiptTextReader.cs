using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using MoneyPenny.Import.Receipts;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>
/// Wählt je Datei den Weg zum Text: PDF mit Textebene direkt, PDF ohne Text und Fotos über die Texterkennung.
/// Der Dateityp kommt aus dem Inhalt, nicht aus der Endung.
/// </summary>
internal sealed class ReceiptTextReader(PdfReceiptTextReader pdf, WindowsOcrReader ocr) : IReceiptTextReader
{
    public async Task<ReceiptText> ReadAsync(byte[] content, CancellationToken ct = default)
    {
        var kind = ReceiptFileType.Detect(content);
        return kind switch
        {
            ReceiptFileKind.Pdf => await ReadPdfAsync(content, ct),
            ReceiptFileKind.Jpeg or ReceiptFileKind.Png or ReceiptFileKind.Heic => await ocr.ReadImageAsync(content, kind, ct),
            _ => throw new DomainException("Unbekanntes Dateiformat – Kassenbons bitte als JPG, PNG, HEIC oder PDF."),
        };
    }

    public async Task<IReadOnlyList<ReceiptText>> ReadOcrVariantsAsync(byte[] content, CancellationToken ct = default)
    {
        var kind = ReceiptFileType.Detect(content);
        if (kind == ReceiptFileKind.Pdf)
        {
            return pdf.SinglePagePhoto(content) is { } photo
                ? await ocr.ReadImageVariantsAsync(photo, ReceiptFileKind.Jpeg, ct)
                : [await ocr.ReadPdfPagesAsync(content, ct)];
        }
        return kind is ReceiptFileKind.Jpeg or ReceiptFileKind.Png or ReceiptFileKind.Heic
            ? await ocr.ReadImageVariantsAsync(content, kind, ct)
            : [];
    }

    private async Task<ReceiptText> ReadPdfAsync(byte[] content, CancellationToken ct)
    {
        var text = pdf.Read(content);
        return text.IsEmpty ? await ReadPdfWithOcrAsync(content, ct) : text;
    }

    /// <summary>Ein reines Foto-PDF über das Foto selbst, sonst die gerenderten Seiten.</summary>
    private async Task<ReceiptText> ReadPdfWithOcrAsync(byte[] content, CancellationToken ct) =>
        pdf.SinglePagePhoto(content) is { } photo
            ? await ocr.ReadImageAsync(photo, ReceiptFileKind.Jpeg, ct)
            : await ocr.ReadPdfPagesAsync(content, ct);
}
