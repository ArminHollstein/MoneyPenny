using MoneyPenny.Domain.Banking;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>Welche Konten eine Auswertung einbezieht; <see cref="AccountIds"/> <c>null</c> = alle.</summary>
public sealed record ReportAccountScope(string Label, IReadOnlySet<int>? AccountIds)
{
    public const string AllAccountsLabel = "Alle Konten";

    public override string ToString() => Label;

    /// <summary>Genau ein Konto – dann zeigt der Sprung zu den Buchungen nur dieses Konto.</summary>
    public int? SingleAccountId => AccountIds is { Count: 1 } ids ? ids.First() : null;

    /// <summary>
    /// „Alle Konten“ und jedes Konto einzeln – archivierte Konten (z. B. aufgelöste gemeinsame Konten) zählen nirgends mit.
    /// Wer alte Zeiträume sehen will, nimmt die Archivierung zurück.
    /// </summary>
    public static IReadOnlyList<ReportAccountScope> Options(IReadOnlyCollection<Account> accounts)
    {
        var active = accounts.Where(a => !a.IsArchived).ToList();
        var allAccounts = active.Count == accounts.Count ? null : active.Select(a => a.Id).ToHashSet();
        var options = new List<ReportAccountScope> { new(AllAccountsLabel, allAccounts) };
        options.AddRange(active
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new ReportAccountScope(a.Name, new HashSet<int> { a.Id })));
        return options;
    }
}
