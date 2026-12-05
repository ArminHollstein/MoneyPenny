using MoneyPenny.Application.Investments.Documents;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Jährliche Kostenaufstellung – rein informativ.</summary>
internal sealed class IngCostReportParser : IIngDocumentParser
{
    public bool CanParse(DocumentLines lines) =>
        lines.Contains("Kostenaufstellung") || lines.Contains("Information über die jährlichen Kosten");

    public SecurityDocument Parse(DocumentLines lines) =>
        IngDocument.Create(SecurityDocumentKind.Informational, "Kostenaufstellung", lines, [], [],
            ["Kostenaufstellung – enthält nichts zu buchen, die Kosten stehen bereits in den einzelnen Abrechnungen."]);
}
