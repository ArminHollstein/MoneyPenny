using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Offener Termin eines Sparplans; <see cref="SuggestedTransactionId"/>: passender, noch nicht zugeordneter Kauf.</summary>
public sealed record OpenExecution(DateOnly DueDate, int? SuggestedTransactionId)
{
    public bool HasSuggestion => SuggestedTransactionId is not null;
}

/// <summary>Kauf, der zu einem Sparplan-Termin gehören könnte – mit den Merkmalen, die für ihn sprechen.</summary>
public sealed record ExecutionCandidate(
    int TransactionId,
    DateOnly Date,
    decimal Quantity,
    decimal Price,
    decimal Volume,
    string? DocumentFileName,
    bool MarkedAsSavingsPlan,
    bool AmountMatches,
    bool IsSuggested);

/// <summary>
/// Ordnet Sparplan-Termine und Käufe einander zu. Ein Termin gilt als ausgeführt, wenn ein Kauf des Plans höchstens
/// <see cref="ToleranceDays"/> daneben liegt. Als Vorschlag für einen offenen Termin dient der nächstgelegene noch nicht
/// zugeordnete Kauf desselben Wertpapiers, der laut Beleg eine Sparplan-Ausführung ist oder genau über die Sparrate lautet.
/// </summary>
public static class SavingsPlanExecutions
{
    public const int ToleranceDays = 5;

    /// <summary>So weit um den Termin werden Käufe im Zuordnungsdialog angeboten.</summary>
    public const int CandidateWindowDays = 20;

    /// <summary>Rundung von Stückzahl × Kurs auf der Abrechnung.</summary>
    private const decimal AmountTolerance = 0.05m;

    /// <summary>Offene Termine der letzten 12 Monate samt Vorschlag; jeder Kauf wird höchstens einem Termin vorgeschlagen.</summary>
    public static IReadOnlyList<OpenExecution> Open(SavingsPlan plan, IReadOnlyCollection<SecurityTransaction> transactions,
        IReadOnlyCollection<DateOnly> skipped, DateOnly today)
    {
        var executed = transactions.Where(t => t.SavingsPlanId == plan.Id).Select(t => t.Date).ToList();
        var candidates = transactions.Where(t => IsCandidate(plan, t) && Supports(plan, t)).ToList();
        var suggested = new HashSet<int>();
        var result = new List<OpenExecution>();
        foreach (var due in plan.DueDates(today).Where(d => d > today.AddYears(-1) && !skipped.Contains(d) && !executed.Any(e => IsNear(e, d))))
        {
            var match = candidates.Where(t => !suggested.Contains(t.Id) && IsNear(t.Date, due)).MinBy(t => Distance(t.Date, due));
            if (match is not null)
            {
                suggested.Add(match.Id);
            }
            result.Add(new OpenExecution(due, match?.Id));
        }
        return result;
    }

    /// <summary>Käufe desselben Wertpapiers ohne Sparplan im weiteren Umfeld des Termins, der nächste zuerst.</summary>
    public static IReadOnlyList<ExecutionCandidate> Candidates(SavingsPlan plan, IEnumerable<SecurityTransaction> transactions, DateOnly due,
        int? suggestedId) =>
        transactions.Where(t => IsCandidate(plan, t) && Distance(t.Date, due) <= CandidateWindowDays)
            .OrderBy(t => Distance(t.Date, due))
            .Select(t => new ExecutionCandidate(t.Id, t.Date, t.Quantity, t.Price, t.SettlementVolume + t.Fees,
                SecurityTransactionNotes.DocumentFileName(t.Notes), SecurityTransactionNotes.IsSavingsPlan(t.Notes), AmountMatches(plan, t),
                t.Id == suggestedId))
            .ToList();

    public static bool IsCandidate(SavingsPlan plan, SecurityTransaction t) =>
        t is { Type: SecurityTransactionType.Buy, SavingsPlanId: null } && t.DepotId == plan.DepotId && t.SecurityId == plan.SecurityId;

    public static bool IsNear(DateOnly execution, DateOnly due) => Distance(execution, due) <= ToleranceDays;

    private static bool Supports(SavingsPlan plan, SecurityTransaction t) => SecurityTransactionNotes.IsSavingsPlan(t.Notes) || AmountMatches(plan, t);

    private static bool AmountMatches(SavingsPlan plan, SecurityTransaction t) => Math.Abs(t.SettlementVolume + t.Fees - plan.Amount) <= AmountTolerance;

    private static int Distance(DateOnly a, DateOnly b) => Math.Abs(a.DayNumber - b.DayNumber);
}
