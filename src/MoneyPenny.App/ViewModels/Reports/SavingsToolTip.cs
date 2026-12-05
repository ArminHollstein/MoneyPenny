using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>Tooltip der Kachel „Überschuss“: Sparquote vorgerechnet, darunter was davon angelegt wurde und wohin.</summary>
public static class SavingsToolTip
{
    public static IReadOnlyList<BreakdownRow> Rows(CashflowSummary total, InvestedSavingsSummary invested)
    {
        var rows = new List<BreakdownRow>
        {
            new(BreakdownRowKind.Header, "Im Zeitraum"),
            new(BreakdownRowKind.Item, "Einnahmen", MoneyFormat.Format(total.Income)),
            new(BreakdownRowKind.Item, "− Ausgaben", MoneyFormat.Format(total.Expenses)),
            new(BreakdownRowKind.Total, "= Überschuss", MoneyFormat.Format(total.Balance, signed: true)),
            new(BreakdownRowKind.Item, "Sparquote (Überschuss ÷ Einnahmen)", MoneyFormat.Percent(total.SavingsRate)),
            new(BreakdownRowKind.Header, "Davon angelegt"),
        };
        rows.AddRange(invested.Targets.Select(t => new BreakdownRow(BreakdownRowKind.SubItem, t.Name, MoneyFormat.Format(t.Amount, signed: true))));
        rows.Add(new(BreakdownRowKind.Total, "= Angelegt", MoneyFormat.Format(invested.Total, signed: true)));
        rows.Add(new(BreakdownRowKind.Item, "Anlagequote (Angelegt ÷ Einnahmen)", MoneyFormat.Percent(invested.RateOf(total.Income))));
        rows.Add(new(BreakdownRowKind.Item, "Auf den Konten geblieben", MoneyFormat.Format(total.Balance - invested.Total, signed: true)));
        rows.Add(new(BreakdownRowKind.Note,
            "Angelegt: Umbuchungen auf Tagesgeld-, Festgeld-, Spar-, Bauspar- und VL-Konten abzüglich Entnahmen, dazu Wertpapierkäufe abzüglich Verkäufe."));
        if (invested.UnlinkedTransfersOut.Count > 0)
        {
            var (count, amount) = (invested.UnlinkedTransfersOut.Count, MoneyFormat.Format(invested.UnlinkedTransfersOut.Amount));
            rows.Add(new(BreakdownRowKind.Note, count == 1
                ? $"Eine ausgehende Umbuchung über {amount} ist nicht verknüpft – ihr Ziel ist unbekannt, sie zählt nicht mit."
                : $"{count} ausgehende Umbuchungen über zusammen {amount} sind nicht verknüpft – ihr Ziel ist unbekannt, sie zählen nicht mit."));
        }
        return rows;
    }
}
