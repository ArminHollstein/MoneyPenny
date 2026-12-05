using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Application.Reports;

/// <summary>Monatliche Budgets je Kategorie und ihr Soll/Ist-Vergleich über einen Zeitraum.</summary>
public sealed class BudgetService(IUnitOfWorkFactory uowFactory)
{
    /// <summary>Soll (Monatsbudgets der berührten Monate, angebrochene anteilig) gegen Ist im Zeitraum.</summary>
    /// <param name="asOf">Stichtag für den anteiligen Fortschritt (Ampel); ohne ihn gilt der Zeitraum als vorbei.</param>
    public async Task<IReadOnlyList<BudgetView>> GetStatusAsync(DateOnly from, DateOnly to, DateOnly? asOf = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var classifier = await uow.LoadClassifierAsync(ct);
        var range = new DateRange(from, to);
        var entries = await uow.Transactions.GetReportEntriesAsync(range, ct);
        var budgets = await uow.Budgets.GetAllAsync(ct);

        var hierarchy = classifier.Hierarchy;
        return BudgetCalculator.StatusFor(budgets, entries, classifier, range, asOf)
            .Select(s => new BudgetView(s, hierarchy.PathOf(s.Budget.CategoryId),
                hierarchy.ColorOf(s.Budget.CategoryId)))
            .OrderBy(v => v.CategoryPath, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<Budget?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Budgets.FindAsync(id, ct);
    }

    public async Task SaveAsync(BudgetDraft draft, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var category = await uow.Categories.FindAsync(draft.CategoryId, ct) ?? throw new DomainException("Bitte eine Kategorie auswählen.");
        if (category.Direction != CategoryDirection.Expense)
        {
            throw new DomainException("Budgets gibt es nur für Ausgabenkategorien.");
        }

        var budget = draft.Id is { } id
            ? await uow.Budgets.FindAsync(id, ct) ?? throw new DomainException("Das Budget existiert nicht mehr.")
            : new Budget();
        budget.CategoryId = draft.CategoryId;
        budget.MonthlyAmount = draft.MonthlyAmount;
        budget.ValidFrom = draft.ValidFrom.FirstOfMonth();
        budget.ValidTo = draft.ValidTo?.LastOfMonth();
        budget.Validate();

        if (draft.Id is null)
        {
            uow.Budgets.Add(budget);
        }
        await uow.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Budgets.FindAsync(id, ct) is { } budget)
        {
            uow.Budgets.Remove(budget);
            await uow.SaveChangesAsync(ct);
        }
    }
}
