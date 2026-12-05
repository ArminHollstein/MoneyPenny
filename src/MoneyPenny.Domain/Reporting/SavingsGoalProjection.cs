namespace MoneyPenny.Domain.Reporting;

/// <summary>Wann ein Sparziel erreicht wird – bei gleichbleibender Sparrate und Rendite. Eine Prognose, keine Zusage.</summary>
public static class SavingsGoalProjection
{
    /// <summary>Längster berechneter Zeitraum; wer länger braucht, erreicht das Ziel praktisch nicht.</summary>
    public const int MaxMonths = 100 * 12;

    /// <summary>Durchschnitt der Monatsüberschüsse (Einnahmen minus Ausgaben); 0 ohne Monate.</summary>
    public static decimal AverageMonthlySavings(IReadOnlyCollection<MonthlyCashflow> months) =>
        months.Count == 0 ? 0 : Math.Round(months.Average(m => m.Summary.Balance), 2);

    /// <summary>
    /// Anzahl Monate, bis <paramref name="start"/> mit monatlicher Sparrate und jährlicher Rendite das Ziel erreicht.
    /// 0, wenn es schon erreicht ist; <c>null</c>, wenn es nie (innerhalb von <see cref="MaxMonths"/>) erreicht wird.
    /// Die Rendite wirkt monatlich auf den Stand vor der Einzahlung (Einzahlung am Monatsende).
    /// </summary>
    public static int? MonthsToReach(decimal start, decimal target, decimal monthlySavings, decimal annualReturn)
    {
        if (start >= target)
        {
            return 0;
        }
        var monthlyFactor = MonthlyFactor(annualReturn);
        var balance = start;
        for (var month = 1; month <= MaxMonths; month++)
        {
            balance = balance * monthlyFactor + monthlySavings;
            if (balance >= target)
            {
                return month;
            }
        }
        return null;
    }

    /// <summary>Stand nach <paramref name="months"/> Monaten, gleiche Annahmen wie <see cref="MonthsToReach"/>.</summary>
    public static decimal ValueAfter(decimal start, decimal monthlySavings, decimal annualReturn, int months)
    {
        var monthlyFactor = MonthlyFactor(annualReturn);
        var balance = start;
        for (var month = 0; month < months; month++)
        {
            balance = balance * monthlyFactor + monthlySavings;
        }
        return Math.Round(balance, 2);
    }

    /// <summary>Gleichwertiger Monatsfaktor zur Jahresrendite, z. B. 5 % p. a. → 1,004074.</summary>
    private static decimal MonthlyFactor(decimal annualReturn) =>
        (decimal)Math.Pow(1 + (double)annualReturn, 1.0 / 12);
}
