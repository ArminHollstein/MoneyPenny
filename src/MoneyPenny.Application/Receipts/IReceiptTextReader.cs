namespace MoneyPenny.Application.Receipts;

public enum ReceiptTextSource
{
    /// <summary>Text direkt aus dem PDF (digitaler Bon, Scanner-App mit Texterkennung) – am zuverlässigsten.</summary>
    PdfText,

    /// <summary>Texterkennung (OCR) aus einem Foto, Scan oder einem PDF ohne Text.</summary>
    Ocr,
}

/// <summary>
/// Gelesener Text eines Bons, Zeile für Zeile von oben nach unten. Ein großer Abstand innerhalb einer Zeile (Name links,
/// Preis rechts) steht als <see cref="TextLineBuilder.ColumnGap"/> – daran trennt der Parser die Spalten.
/// </summary>
public sealed record ReceiptText(IReadOnlyList<string> Lines, ReceiptTextSource Source)
{
    public bool IsEmpty => Lines.Count == 0;
}

/// <summary>Liest den Text eines Kassenbons aus Bild oder PDF – lokal, ohne Cloud.</summary>
public interface IReceiptTextReader
{
    /// <summary>Bevorzugt die Textebene eines PDFs; ohne sie die Texterkennung.</summary>
    /// <exception cref="Domain.Common.DomainException">Datei unbekannt oder nicht lesbar, Texterkennung nicht verfügbar.</exception>
    Task<ReceiptText> ReadAsync(byte[] content, CancellationToken ct = default);

    /// <summary>
    /// Weitere Lesarten über die eigene Texterkennung: bei kleiner Schrift in mehreren Vergrößerungen, weil die OCR an der
    /// Qualitätsgrenze je Größe andere Fehler macht. Für die Auswahl über die Summenkontrolle (<see cref="ReceiptRecognizer"/>).
    /// </summary>
    Task<IReadOnlyList<ReceiptText>> ReadOcrVariantsAsync(byte[] content, CancellationToken ct = default);
}
