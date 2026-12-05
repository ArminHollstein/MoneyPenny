using MoneyPenny.Application.Investments.Documents;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Liest PDF-Belege des ING Direkt-Depots; die Belegart bestimmt den zuständigen Parser.</summary>
public sealed class IngSecurityDocumentReader : ISecurityDocumentReader
{
    private static readonly IIngDocumentParser[] Parsers =
    [
        new IngCostReportParser(),
        new IngDepotStatementParser(),
        new IngTransferParser(),
        new IngIncomeParser(),
        new IngTradeParser(),
    ];

    public SecurityDocument Read(byte[] content)
    {
        IReadOnlyList<string> lines;
        try
        {
            lines = PdfTextExtractor.ExtractLines(content);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // PdfPig wirft je nach Defekt unterschiedliche Ausnahmetypen.
            return SecurityDocument.Unrecognized("Die Datei ist kein lesbares PDF.");
        }
        return Parse(lines);
    }

    internal static SecurityDocument Parse(IReadOnlyList<string> text)
    {
        var lines = new DocumentLines(text);
        if (lines.All.Count == 0)
        {
            return SecurityDocument.Unrecognized("Das PDF enthält keinen Text (eingescannt?).");
        }
        if (!lines.Contains("ING-DiBa"))
        {
            return SecurityDocument.Unrecognized("Bisher werden nur Belege des ING Direkt-Depots erkannt.");
        }
        return Parsers.FirstOrDefault(p => p.CanParse(lines))?.Parse(lines)
               ?? SecurityDocument.Unrecognized("Diese Belegart ist noch nicht bekannt.");
    }
}
