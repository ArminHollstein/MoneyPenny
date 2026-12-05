using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Reports;

/// <summary>Steuer-Jahresübersicht über alle Konten und Depots – auch archivierte, denn das Steuerjahr betrifft sie noch.</summary>
public sealed class TaxYearReportService(IUnitOfWorkFactory uowFactory)
{
    public async Task<TaxYearReport> GetAsync(int year, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var entries = await uow.Transactions.GetReportEntriesIncludingArchivedAsync(
            new DateRange(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31)), ct);
        var transactions = await uow.Investments.GetTransactionsAsync(ct: ct);
        var depots = await uow.Investments.GetDepotsAsync(includeArchived: true, ct);
        var securities = (await uow.Investments.GetSecuritiesAsync(ct)).ToDictionary(s => s.Id);
        var interestCategoryId = classifier.Hierarchy.All.FirstOrDefault(c => c.SystemKey == SystemCategoryKey.Interest)?.Id;

        bool IsPreciousMetal(int securityId) => securities.GetValueOrDefault(securityId)?.IsPreciousMetal == true;

        return new TaxYearReport(
            year,
            TaxYearStatistics.CategoryTotals(entries, classifier),
            TaxYearStatistics.CapitalIncome(year, entries, classifier, interestCategoryId, transactions, IsPreciousMetal),
            interestCategoryId,
            TaxExemptions.Summarize(depots, await uow.Investments.GetExemptionOrdersAsync(year, ct), transactions, year),
            TaxYearStatistics.PreciousMetalSales(year, transactions, IsPreciousMetal)
                .Select(s => new PreciousMetalSaleView(s,
                    securities.GetValueOrDefault(s.Sale.SecurityId!.Value)?.Name ?? "",
                    depots.FirstOrDefault(d => d.Id == s.Sale.DepotId)?.Name ?? ""))
                .ToList());
    }
}
