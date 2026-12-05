using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Bestandsveränderung durch Depotübertrag (Eingang oder Ausgang) – ohne Kurse und Einstand.</summary>
internal sealed class IngTransferParser : IIngDocumentParser
{
    public bool CanParse(DocumentLines lines) => lines.Lines("Übertrag Eingang", "Übertrag Ausgang").Any();

    public SecurityDocument Parse(DocumentLines lines)
    {
        var incoming = lines.Lines("Übertrag Eingang").Any();
        var type = incoming ? SecurityTransactionType.DeliveryIn : SecurityTransactionType.DeliveryOut;
        var warnings = new List<string>();
        var transactions = new List<DocumentTransaction>();

        foreach (var row in PositionRows.Read(lines))
        {
            var date = DocumentLines.FirstDate(row.Rest) ?? lines.DocumentDate();
            if (row.Security is null || row.Quantity is not > 0 || date is null)
            {
                warnings.Add($"{PositionRows.NameOf(row.Rest)}: {(row.Security is null ? "ISIN" : row.Quantity is not > 0 ? "Stückzahl" : "Datum")} nicht lesbar.");
                continue;
            }
            transactions.Add(new DocumentTransaction(type, row.Security, date.Value, row.Quantity.Value, 0, 0, 0, 0, null, null, null, null, false));
        }

        if (incoming && transactions.Count > 0)
        {
            warnings.Add("Der Beleg enthält keinen Einstand. Nach dem Import in der Transaktion den Kaufkurs nachtragen – sonst zählt der ganze Wert als Gewinn.");
        }
        return IngDocument.Create(type == SecurityTransactionType.DeliveryIn ? SecurityDocumentKind.DeliveryIn : SecurityDocumentKind.DeliveryOut,
            incoming ? "Übertrag Eingang" : "Übertrag Ausgang", lines, transactions, [], warnings);
    }
}
