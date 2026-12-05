using System.Globalization;
using System.Text;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Application.Reports;

/// <summary>Steuer-Jahresübersicht als CSV für Excel (Semikolon, Dezimalkomma): ein Block je Bereich, durch eine Leerzeile getrennt.</summary>
public static class TaxYearCsv
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static string Build(TaxYearReport report)
    {
        var csv = new StringBuilder();
        void Row(params string[] cells) => csv.AppendLine(string.Join(';', cells.Select(Escape)));
        void Gap() => csv.AppendLine();

        Row($"Steuer-Jahresübersicht {report.Year}");
        Row("Orientierung, keine Steuerberatung – maßgeblich sind die Steuerbescheinigungen der Banken.");
        Gap();

        Row("Steuerrelevante Kategorien");
        Row("Kategorie", "Art", "Betrag");
        foreach (var c in report.Categories)
        {
            Row(c.Path, c.Direction == CategoryDirection.Income ? "Einnahme" : "Ausgabe", Money(c.Amount));
        }
        Gap();

        var income = report.CapitalIncome;
        Row("Kapitalerträge");
        Row("Position", "Betrag");
        Row("Dividenden und Ausschüttungen (brutto)", Money(income.Dividends));
        Row("Zinsen", Money(income.Interest));
        Row("Veräußerungsgewinne (Durchschnittseinstand)", Money(income.RealizedGains));
        Row("Vorabpauschale", Money(income.AdvanceLumpSum));
        Row("Summe", Money(income.Total));
        Row("Einbehaltene Steuern (abzüglich Erstattungen)", Money(income.TaxesPaid));
        Gap();

        Row("Freistellungsauftrag");
        Row("Bank", "Freistellungsauftrag", "Verbraucht", "Verbleibend");
        foreach (var e in report.Exemptions)
        {
            Row(e.BankName, Money(e.Amount), Money(e.Used), Money(e.Remaining));
        }
        Gap();

        Row("Edelmetall-Verkäufe");
        Row("Datum", "Wertpapier", "Depot", "Steuerpflichtige Stück", "Steuerpflichtiger Gewinn");
        foreach (var s in report.PreciousMetalSales)
        {
            Row(s.Sale.Sale.Date.ToString("dd.MM.yyyy", German), s.SecurityName, s.DepotName,
                s.Sale.TaxableQuantity.ToString("0.####", German), Money(s.Sale.TaxableGain));
        }
        return csv.ToString();
    }

    private static string Money(decimal amount) => amount.ToString("0.00", German);

    private static string Escape(string cell) =>
        cell.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
}
