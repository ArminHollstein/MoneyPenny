using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Reports;

/// <summary>Erkennt Abos, Verträge und regelmäßige Einnahmen aus den Buchungen – ohne archivierte Konten, die haben keine laufenden Verträge mehr.</summary>
public sealed class RecurringPaymentService(IUnitOfWorkFactory uowFactory)
{
    /// <summary>
    /// Erkennung aus den Buchungen von <paramref name="from"/> bis <paramref name="asOf"/>; Jahresbeiträge mit drei Zahlungen
    /// brauchen etwa drei Jahre. <paramref name="accountIds"/>: nur diese Konten, <c>null</c> = alle.
    /// </summary>
    /// <param name="includeSavings">
    /// Auch Sparraten: Umbuchungen von den gewählten Girokonten auf andere Konten und Wertpapierkäufe – wie in der
    /// Dashboard-Kachel „Verfügbar“ (<see cref="RecurringTransferEntries"/>), gemeinsam mit den übrigen Buchungen erkannt.
    /// </param>
    public async Task<IReadOnlyList<RecurringPaymentView>> DetectAsync(DateOnly from, DateOnly asOf, IReadOnlySet<int>? accountIds = null,
        bool includeSavings = false, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var active = await uow.Accounts.GetAllAsync(includeArchived: false, ct);
        var accounts = active.ToDictionary(a => a.Id, a => a.Name);
        var range = new DateRange(from, asOf);
        var entries = (await uow.Transactions.GetReportEntriesAsync(range, ct))
            .Where(e => !e.IsPending && accounts.ContainsKey(e.AccountId) && (accountIds is null || accountIds.Contains(e.AccountId)));

        var savings = includeSavings ? await LoadSavingsAsync(uow, active, accountIds, range, ct) : [];
        var savingIds = savings.Select(e => e.TransactionId).ToHashSet();
        var hierarchy = classifier.Hierarchy;
        return RecurringDetector.Detect(entries.Concat(savings), asOf)
            .Select(p =>
            {
                var category = p.CategoryId is { } id ? hierarchy.Find(id) : null;
                return new RecurringPaymentView(p, accounts.GetValueOrDefault(p.AccountId) ?? "",
                    category is null ? null : hierarchy.PathOf(category.Id),
                    category is null ? null : hierarchy.ColorOf(category.Id),
                    IsSaving: p.TransactionIds.Any(savingIds.Contains));
            })
            .ToList();
    }

    private static async Task<List<ReportEntry>> LoadSavingsAsync(IUnitOfWork uow, IReadOnlyList<Account> active, IReadOnlySet<int>? accountIds,
        DateRange range, CancellationToken ct)
    {
        var checking = active.Where(a => a.Type == AccountType.Checking && (accountIds is null || accountIds.Contains(a.Id)))
            .Select(a => a.Id).ToHashSet();
        return checking.Count == 0
            ? []
            : RecurringTransferEntries.From(await uow.Transactions.GetExcludedBookingsAsync(range, ct), checking,
                active.ToDictionary(a => a.Id, a => a.Name)).ToList();
    }
}
