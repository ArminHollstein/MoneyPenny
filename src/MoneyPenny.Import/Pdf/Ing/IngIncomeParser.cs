using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Import.Pdf.Ing;

/// <summary>Ertragsabrechnung: Dividende bzw. Ausschüttung oder Vorabpauschale.</summary>
internal sealed class IngIncomeParser : IIngDocumentParser
{
    private static readonly string[] Titles =
        ["Vorabpauschale", "Dividendengutschrift", "Ausschüttung", "Ertragsgutschrift", "Ertragsausschüttung", "Ertragsthesaurierung"];

    /// <summary>Einbehaltene Steuern auf Erträge; reine Info-Zeilen ("davon anrechenbare …") beginnen anders.</summary>
    private static readonly string[] IncomeTaxLabels = ["QuSt", "Quellensteuer", .. IngDocument.TaxLabels];

    public bool CanParse(DocumentLines lines) =>
        (lines.Lines("Zahltag").Any() || lines.Lines("Ex-Tag").Any()) && lines.All.Any(l => Titles.Any(t => DocumentLines.StartsWithWord(l, t)));

    public SecurityDocument Parse(DocumentLines lines)
    {
        var isLumpSum = lines.All.Any(l => l.Equals("Vorabpauschale", StringComparison.OrdinalIgnoreCase)) || lines.Lines("Vorabpauschale per Stück").Any();
        var title = isLumpSum ? "Vorabpauschale" : lines.All.First(l => Titles.Any(t => DocumentLines.StartsWithWord(l, t)));
        var kind = isLumpSum ? SecurityDocumentKind.AdvanceLumpSum : SecurityDocumentKind.Dividend;
        var warnings = new List<string>();

        var security = lines.Security();
        var quantity = lines.Line("Nominale") is { } nominal ? DocumentLines.Quantity(nominal) ?? 0 : 0;
        var date = lines.Date("Zahltag") ?? lines.Date("Ex-Tag") ?? lines.DocumentDate();
        if (security is null || date is null)
        {
            warnings.Add(security is null ? "ISIN nicht lesbar." : "Zahltag nicht lesbar.");
            return IngDocument.Create(kind, title, lines, [], [], warnings);
        }

        var transaction = isLumpSum
            ? AdvanceLumpSum(lines, security, date.Value, quantity, warnings)
            : Dividend(lines, security, date.Value, quantity, warnings);
        return IngDocument.Create(kind, title, lines, transaction is null ? [] : [transaction], [], warnings);
    }

    private static DocumentTransaction? Dividend(DocumentLines lines, DocumentSecurity security, DateOnly date, decimal quantity, List<string> warnings)
    {
        var rate = IngDocument.ExchangeRate(lines);
        var gross = IngDocument.EuroAmount(lines, "Brutto", rate);
        var taxes = IngDocument.Sum(lines, IncomeTaxLabels, rate);
        var net = IngDocument.SignedTotal(lines, "Gesamtbetrag");

        if (gross is null && net is not null)
        {
            gross = net + taxes;
        }
        else if (gross is not null && net is not null && taxes == 0)
        {
            taxes = gross.Value - net.Value;
        }

        if (gross is not > 0)
        {
            warnings.Add("Bruttobetrag nicht lesbar.");
            return null;
        }
        if (net is not null && gross - taxes != net)
        {
            warnings.Add($"Gesamtbetrag laut Beleg {IngDocument.Money(net.Value)}, berechnet {IngDocument.Money(gross.Value - taxes)} – bitte Steuern prüfen.");
        }
        return new DocumentTransaction(SecurityTransactionType.Dividend, security, date, quantity, 0, gross.Value, 0, taxes,
            IngDocument.ExemptionUsed(lines), net, null, null, false);
    }

    /// <summary>
    /// Vorabpauschale: Bemessungsgrundlage aus "Vorabpauschale gem. § 18 InvStG" (sonst Stück × Betrag je Stück),
    /// Steuern aus den Steuerzeilen bzw. dem Gesamtbetrag zu Lasten.
    /// </summary>
    private static DocumentTransaction? AdvanceLumpSum(DocumentLines lines, DocumentSecurity security, DateOnly date, decimal quantity, List<string> warnings)
    {
        var basis = lines.Money("Vorabpauschale gem.");
        if (basis is null && lines.Money("Vorabpauschale per Stück") is { } perShare && quantity > 0)
        {
            basis = Math.Round(perShare * quantity, 2, MidpointRounding.AwayFromZero);
        }

        var taxes = IngDocument.Sum(lines, IngDocument.TaxLabels);
        if (taxes == 0 && IngDocument.SignedTotal(lines, "Gesamtbetrag") is < 0 and var charged)
        {
            taxes = -charged;
        }

        if (basis is null && taxes == 0)
        {
            warnings.Add("Höhe der Vorabpauschale nicht lesbar.");
            return null;
        }
        return new DocumentTransaction(SecurityTransactionType.AdvanceLumpSum, security, date, quantity, 0, basis ?? 0, 0, taxes,
            IngDocument.ExemptionUsed(lines), taxes == 0 ? null : -taxes, null, null, false);
    }
}
