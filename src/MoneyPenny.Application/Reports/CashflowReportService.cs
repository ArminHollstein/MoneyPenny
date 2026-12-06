using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Reports;

/// <summary>Einnahmen/Ausgaben je Monat, Kategorien, Tags und größte Empfänger eines Zeitraums.</summary>
public sealed class CashflowReportService(IUnitOfWorkFactory uowFactory)
{
    private const int TopCounterpartyCount = 10;

    /// <param name="accountIds">Nur diese Konten; <c>null</c> = alle.</param>
    public async Task<DateOnly?> GetFirstBookingDateAsync(IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Transactions.GetFirstBookingDateAsync(accountIds, ct);
    }

    /// <summary>Beginn von „Alles“ in den Auswertungen: die erste Einnahme oder Ausgabe, nicht die erste Buchung überhaupt.</summary>
    /// <param name="accountIds">Nur diese Konten; <c>null</c> = alle.</param>
    public async Task<DateOnly?> GetFirstIncomeOrExpenseDateAsync(IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Transactions.GetFirstIncomeOrExpenseDateAsync(accountIds, ct);
    }

    /// <summary>Einnahmen, Ausgaben und Fixkosten je Abschnitt (Tag, Woche … Jahr) – für die Diagramme der Auswertung.</summary>
    /// <param name="accountIds">Nur diese Konten; <c>null</c> = alle.</param>
    public async Task<IReadOnlyList<PeriodCashflow>> GetCashflowByPeriodAsync(DateOnly from, DateOnly to, TimeGranularity granularity,
        IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var entries = await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct);
        return CashflowStatistics.ByPeriod(entries, await uow.LoadClassifierAsync(ct), from, to, granularity);
    }

    /// <param name="accountIds">Nur diese Konten; <c>null</c> = alle.</param>
    public async Task<CashflowReport> GetCashflowAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var entries = await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct);
        var previousYear = await GetPreviousYearAsync(uow, classifier, from, to, accountIds, ct);

        return new CashflowReport(
            CashflowStatistics.ByMonth(entries, classifier, from, to),
            CashflowStatistics.Summarize(entries, classifier),
            CashflowStatistics.FixedExpenses(entries, classifier),
            previousYear,
            CounterpartyRanking.Top(entries, classifier, CategoryDirection.Expense, TopCounterpartyCount),
            CounterpartyRanking.Top(entries, classifier, CategoryDirection.Income, TopCounterpartyCount));
    }

    private static async Task<CashflowSummary?> GetPreviousYearAsync(IUnitOfWork uow, CategoryClassifier classifier,
        DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds, CancellationToken ct)
    {
        var entries = await GetPreviousYearEntriesAsync(uow, from, to, accountIds, ct);
        return entries is null ? null : CashflowStatistics.Summarize(entries, classifier);
    }

    /// <summary>Buchungsteile des Vorjahreszeitraums; <c>null</c>, wenn die Buchungen nicht so weit zurückreichen.</summary>
    private static async Task<List<ReportEntry>?> GetPreviousYearEntriesAsync(IUnitOfWork uow, DateOnly from, DateOnly to,
        IReadOnlySet<int>? accountIds, CancellationToken ct)
    {
        var previousFrom = from.AddYears(-1);
        if (await uow.Transactions.GetFirstIncomeOrExpenseDateAsync(accountIds, ct) is not { } first || first > previousFrom)
        {
            return null;
        }
        return await uow.GetReportEntriesAsync(new DateRange(previousFrom, to.AddYears(-1)), accountIds, ct);
    }

    /// <summary>
    /// Durchschnittlicher Monatsüberschuss der letzten bis zu <paramref name="maxMonths"/> abgeschlossenen Monate vor
    /// <paramref name="today"/>; beginnt frühestens mit dem Monat der ersten Einnahme oder Ausgabe. <c>null</c> ohne volle Monate.
    /// </summary>
    public async Task<AverageSavings?> GetAverageSavingsAsync(DateOnly today, int maxMonths = 12, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Transactions.GetFirstIncomeOrExpenseDateAsync(accountIds, ct) is not { } first)
        {
            return null;
        }
        var to = today.FirstOfMonth().AddDays(-1);
        var from = Latest(today.FirstOfMonth().AddMonths(-maxMonths), first.FirstOfMonth());
        if (from > to)
        {
            return null;
        }

        var classifier = await uow.LoadClassifierAsync(ct);
        var entries = await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct);
        var months = CashflowStatistics.ByMonth(entries, classifier, from, to);
        return new AverageSavings(SavingsGoalProjection.AverageMonthlySavings(months), months.Count);
    }

    private static DateOnly Latest(DateOnly a, DateOnly b) => a > b ? a : b;

    /// <summary>Umbuchungen und Wertpapierhandel im Zeitraum – sie zählen weder als Einnahme noch als Ausgabe.</summary>
    public async Task<ExcludedBookingsSummary> GetExcludedAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return ExcludedBookings.Summarize(await uow.Transactions.GetExcludedBookingsAsync(new DateRange(from, to), ct), accountIds);
    }

    /// <summary>
    /// Im Zeitraum angelegtes Geld der ausgewerteten Konten: Umbuchungen auf Anlagekonten und Wertpapierhandel, je Ziel
    /// (Anlagekonto bzw. Depot) – Grundlage der Anlagequote.
    /// </summary>
    public async Task<InvestedSavingsSummary> GetInvestedSavingsAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var savingsAccounts = (await uow.Accounts.GetAllAsync(includeArchived: true, ct))
            .Where(a => a.Type.IsSavings())
            .ToDictionary(a => a.Id, a => a.Name);
        var depotNames = (await uow.Investments.GetDepotsAsync(includeArchived: true, ct)).ToDictionary(d => d.Id, d => d.Name);
        var depotOfBooking = (await uow.Investments.GetTransactionsAsync(ct: ct))
            .Where(t => t.CashTransactionId is not null && depotNames.ContainsKey(t.DepotId))
            .GroupBy(t => t.CashTransactionId!.Value)
            .ToDictionary(g => g.Key, g => depotNames[g.First().DepotId]);
        var bookings = await uow.Transactions.GetExcludedBookingsAsync(new DateRange(from, to), ct);
        return InvestedSavings.Calculate(bookings, accountIds, savingsAccounts, depotOfBooking);
    }

    public async Task<UncategorizedSummary> GetUncategorizedAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var entries = await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct);
        var uncategorized = entries.Where(e => e.CategoryId is null).ToList();
        return new UncategorizedSummary(
            uncategorized.Select(e => e.TransactionId).Distinct().Count(),
            CashflowStatistics.Summarize(uncategorized, classifier).Expenses,
            CashflowStatistics.Summarize(entries, classifier).Expenses);
    }

    public async Task<PendingSummary> GetPendingAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var pending = (await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct)).Where(e => e.IsPending).ToList();
        return new PendingSummary(pending.Select(e => e.TransactionId).Distinct().ToList(), pending.Sum(e => e.Amount));
    }

    /// <summary>Ausgaben und Einnahmen je Tag; Buchungen mit mehreren Tags zählen bei jedem voll.</summary>
    public async Task<IReadOnlyList<TagTotal>> GetTagTotalsAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var range = new DateRange(from, to);
        var entries = await uow.GetReportEntriesAsync(range, accountIds, ct);
        var tags = await uow.Transactions.GetTagsByTransactionAsync(range, ct);
        return TagStatistics.ByTag(entries, tags, classifier);
    }

    public async Task<CategoryBreakdownReport> GetCategoryBreakdownAsync(DateOnly from, DateOnly to, CategoryDirection direction,
        int? parentId, IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var entries = await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct);

        var path = parentId is { } id
            ? classifier.Hierarchy.AncestorsAndSelf(id).Reverse().Select(c => new CategoryCrumb(c.Id, c.Name)).ToList()
            : [];
        var shares = CategoryBreakdown.Of(entries, classifier, direction, parentId);
        if (await GetPreviousYearEntriesAsync(uow, from, to, accountIds, ct) is { } previousEntries)
        {
            shares = CategoryBreakdown.WithPrevious(shares, CategoryBreakdown.Of(previousEntries, classifier, direction, parentId));
        }
        return new CategoryBreakdownReport(shares, path);
    }

    /// <summary>Einnahmen oder Ausgaben je Kategorie der Ebene <paramref name="parentId"/> und Abschnitt – für die gestapelten Säulen.</summary>
    /// <param name="accountIds">Nur diese Konten; <c>null</c> = alle.</param>
    public async Task<CategoryTrend> GetCategoryTrendAsync(DateOnly from, DateOnly to, TimeGranularity granularity, CategoryDirection direction,
        int? parentId, IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var entries = await uow.GetReportEntriesAsync(new DateRange(from, to), accountIds, ct);
        return CategoryTrend.Of(entries, classifier, direction, parentId, from, to, granularity);
    }
}

internal static class ReportQueries
{
    /// <summary>Buchungsteile für Auswertungen, optional nur aus bestimmten Konten.</summary>
    public static async Task<List<ReportEntry>> GetReportEntriesAsync(this IUnitOfWork uow, DateRange range, IReadOnlySet<int>? accountIds,
        CancellationToken ct)
    {
        var entries = await uow.Transactions.GetReportEntriesAsync(range, ct);
        return accountIds is null ? entries : entries.Where(e => accountIds.Contains(e.AccountId)).ToList();
    }

    public static async Task<CategoryClassifier> LoadClassifierAsync(this IUnitOfWork uow, CancellationToken ct) =>
        new(new CategoryHierarchy(await uow.Categories.GetAllAsync(ct)));
}
