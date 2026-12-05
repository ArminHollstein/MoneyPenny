using System.Text;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels;

/// <summary>Texte der Dashboard-Kachel „Verfügbar“: Kurzfassung unter dem Betrag und die ganze Rechnung als Tooltip.</summary>
public static class AvailableMoneyText
{
    /// <summary>"Start 2.340,00 € · 3 % ausgegeben" – ohne Prozent, wenn das Konto zu Monatsbeginn im Minus war.</summary>
    public static string Summary(AvailableMoney money)
    {
        var start = $"Start {MoneyFormat.Format(money.Start)}";
        return money.SpentShare is { } share ? $"{start} · {share.ToString("P0", MoneyFormat.Culture)} ausgegeben" : start;
    }

    /// <summary>Anteil für den Fortschrittsbalken, 0–100; überzogen oder nach Erstattungen begrenzt.</summary>
    public static double SpentPercent(AvailableMoney money) =>
        money.SpentShare is { } share ? (double)Math.Clamp(share * 100, 0, 100) : 0;

    /// <param name="monthStart">Erster des laufenden Monats – der Startsaldo gilt am Tag davor.</param>
    public static string ToolTip(AvailableMoney money, DateOnly monthStart)
    {
        var previousMonth = monthStart.AddDays(-1).ToString("MMMM", MoneyFormat.Culture);
        var text = new StringBuilder()
            .AppendLine($"Saldo der Girokonten ({string.Join(", ", money.Accounts.Select(a => a.Name))}) zu Monatsbeginn und was seitdem geschah:")
            .AppendLine($"Start (Ende {previousMonth}): {MoneyFormat.Format(money.Start)}")
            .AppendLine($"+ Einnahmen: {MoneyFormat.Format(money.Income)}")
            .AppendLine($"− Ausgaben: {MoneyFormat.Format(money.Expenses)}");
        if (money.SetAside != 0)
        {
            text.AppendLine($"− zurückgelegt (Umbuchungen auf andere Konten): {MoneyFormat.Format(money.SetAside)}");
        }
        if (money.Securities != 0)
        {
            text.AppendLine($"− Wertpapiere (Käufe minus Verkäufe): {MoneyFormat.Format(money.Securities)}");
        }
        text.Append($"= jetzt: {MoneyFormat.Format(money.Current)}");
        if (money.Difference != 0)
        {
            text.AppendLine().Append($"Abweichung: {MoneyFormat.Format(money.Difference, signed: true)} – Startsaldo und Buchungen ergeben nicht den heutigen Saldo.");
        }
        return text.AppendLine().AppendLine()
            .Append("Erstattungen mindern die Ausgaben, Umbuchungen zwischen Girokonten zählen nicht. Der Balken zeigt die Ausgaben im Verhältnis zu Start + Einnahmen.")
            .ToString();
    }
}
