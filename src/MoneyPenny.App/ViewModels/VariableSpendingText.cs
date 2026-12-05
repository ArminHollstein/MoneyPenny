using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels;

/// <summary>Texte zur Schätzung der variablen Ausgaben in der Dashboard-Kachel „Verfügbar“.</summary>
public static class VariableSpendingText
{
    /// <summary>Was nach festen Zahlungen und üblichen variablen Ausgaben am Monatsende voraussichtlich übrig ist.</summary>
    public static decimal ExpectedLeft(decimal currentBalance, UpcomingPaymentList upcoming, VariableSpendingEstimate estimate) =>
        currentBalance - upcoming.Total - estimate.ExpectedRest;

    /// <summary>"nach üblichen Ausgaben voraussichtlich ~ 760,00 €"</summary>
    public static string Summary(decimal currentBalance, UpcomingPaymentList upcoming, VariableSpendingEstimate estimate) =>
        $"nach üblichen Ausgaben voraussichtlich ~ {MoneyFormat.Format(ExpectedLeft(currentBalance, upcoming, estimate))}";

    /// <summary>Grundlage der Schätzung für den Tooltip.</summary>
    public static string ToolTip(decimal currentBalance, UpcomingPaymentList upcoming, VariableSpendingEstimate estimate)
    {
        var months = string.Join(" / ", estimate.Months.Select(m => MoneyFormat.Format(m.Amount)));
        var first = estimate.Months[0].Month.ToString("MMM", MoneyFormat.Culture).TrimEnd('.');
        var last = estimate.Months[^1].Month.ToString("MMM", MoneyFormat.Culture).TrimEnd('.');
        var days = estimate.RemainingDays == 1 ? "den letzten Tag" : $"die restlichen {estimate.RemainingDays} Tage";
        return string.Join(Environment.NewLine,
            $"Übliche variable Ausgaben ({first}–{last}: {months}) → typisch {MoneyFormat.Format(estimate.TypicalMonth)} im Monat (Median),",
            $"für {days} ≈ {MoneyFormat.Format(estimate.ExpectedRest)}.",
            $"Voraussichtlich übrig: {MoneyFormat.Format(ExpectedLeft(currentBalance, upcoming, estimate))} = Saldo jetzt − noch fällig − übliche Ausgaben.",
            "Variabel: Ausgaben ohne Fixkosten-Kategorie, ohne erkannte Abos und Sparraten. Schon Ausgegebenes in diesem Monat wird nicht angerechnet.");
    }
}
