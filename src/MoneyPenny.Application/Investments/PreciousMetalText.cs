using System.Globalization;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Anzeigetexte zu physischen Edelmetallen: Bestand in Gramm und Unzen, Haltedauer-Hinweis.</summary>
public static class PreciousMetalText
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>„Gold · 31,1 g je Stück“ für die Wertpapierliste.</summary>
    public static string Describe(Security security) =>
        $"{MetalName(security.Metal)} · {Grams(security.FineWeightGrams ?? 0)} je Stück";

    /// <summary>Zeile unter dem Namen einer Position: ISIN bzw. bei Edelmetall Metall, Gesamtgewicht und Steuerhinweis.</summary>
    public static string Subtitle(Security security, decimal quantity, TaxFreeStatus? taxFree)
    {
        if (!security.IsPreciousMetal)
        {
            return security.Isin;
        }
        var total = quantity * (security.FineWeightGrams ?? 0);
        var text = $"{MetalName(security.Metal)} · {Grams(total)} ({PreciousMetals.GramsToOunces(total).ToString("0.00", German)} Unzen)";
        return taxFree is null ? text : $"{text} · {ShortTaxHint(taxFree)}";
    }

    public static string ShortTaxHint(TaxFreeStatus status) => status switch
    {
        { IsFullyTaxFree: true } => "steuerfrei",
        { IsPartlyTaxFree: true, AllTaxFreeFrom: { } from } => $"teils steuerfrei, Rest ab {from:dd.MM.yyyy}",
        { AllTaxFreeFrom: { } from } => $"steuerfrei ab {from:dd.MM.yyyy}",
        _ => "",
    };

    /// <summary>Ausführlicher Hinweis als Tooltip; <c>null</c>, wenn es nichts zu sagen gibt.</summary>
    public static string? TaxToolTip(Security security, TaxFreeStatus? status)
    {
        if (!security.IsPreciousMetal || status is null)
        {
            return null;
        }
        var detail = status.IsFullyTaxFree
            ? "Alle Stücke werden länger als ein Jahr gehalten – ein Verkauf ist steuerfrei."
            : $"{status.TaxFreeQuantity.ToString("#,##0.######", German)} von {status.Quantity.ToString("#,##0.######", German)} Stück " +
              $"sind länger als ein Jahr im Bestand. Der ganze Bestand ist ab {status.AllTaxFreeFrom:dd.MM.yyyy} steuerfrei.";
        return detail + "\nMaßgeblich ist das Datum der Einlieferung bzw. des Kaufs, Verkäufe zählen die ältesten Stücke zuerst (FIFO). Keine Steuerberatung.";
    }

    private static string MetalName(Metal? metal) => metal switch
    {
        Metal.Gold => "Gold",
        Metal.Silver => "Silber",
        _ => "Edelmetall",
    };

    private static string Grams(decimal grams) => $"{grams.ToString("#,##0.##", German)} g";
}
