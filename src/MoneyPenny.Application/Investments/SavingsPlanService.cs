using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Sparpläne und Freistellungsaufträge.</summary>
public sealed class SavingsPlanService(IUnitOfWorkFactory uowFactory)
{
    /// <summary>Sparpläne mit offenen Terminen der letzten 12 Monate bis <paramref name="today"/>, je Termin mit Vorschlag.</summary>
    public async Task<IReadOnlyList<SavingsPlanView>> GetAllAsync(int depotId, DateOnly today, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var plans = await uow.Investments.GetSavingsPlansAsync(depotId, ct);
        var transactions = await uow.Investments.GetTransactionsAsync(depotId, ct);
        var skips = (await uow.Investments.GetSavingsPlanSkipsAsync(depotId, ct)).ToLookup(s => s.SavingsPlanId, s => s.DueDate);

        return plans.Select(p => new SavingsPlanView(p,
                SavingsPlanExecutions.Open(p, transactions, skips[p.Id].ToHashSet(), today),
                skips[p.Id].Where(d => d > today.AddYears(-1)).Order().ToList()))
            .OrderByDescending(v => v.Plan.IsActive).ThenBy(v => v.Plan.Security?.Name)
            .ToList();
    }

    /// <summary>Käufe, die zum Termin passen könnten; der Vorschlag ist markiert.</summary>
    public async Task<IReadOnlyList<ExecutionCandidate>> GetCandidatesAsync(int planId, DateOnly due, DateOnly today, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var plan = await FindPlanAsync(uow, planId, ct);
        var transactions = await uow.Investments.GetTransactionsAsync(plan.DepotId, ct);
        var skipped = (await uow.Investments.GetSavingsPlanSkipsAsync(plan.DepotId, ct)).Where(s => s.SavingsPlanId == planId).Select(s => s.DueDate).ToHashSet();
        var suggestion = SavingsPlanExecutions.Open(plan, transactions, skipped, today).FirstOrDefault(e => e.DueDate == due)?.SuggestedTransactionId;
        return SavingsPlanExecutions.Candidates(plan, transactions, due, suggestion);
    }

    /// <summary>Ordnet einen Kauf dem Sparplan zu.</summary>
    public async Task LinkAsync(int planId, int transactionId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var plan = await FindPlanAsync(uow, planId, ct);
        var transaction = await uow.Investments.FindTransactionAsync(transactionId, ct);
        if (transaction is null || !SavingsPlanExecutions.IsCandidate(plan, transaction))
        {
            throw new DomainException("Dieser Kauf lässt sich dem Sparplan nicht zuordnen – bitte die Ansicht neu laden.");
        }
        transaction.SavingsPlanId = plan.Id;
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Übernimmt alle Vorschläge des Sparplans und liefert, wie viele Käufe zugeordnet wurden.</summary>
    public async Task<int> LinkAllSuggestedAsync(int planId, DateOnly today, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var plan = await FindPlanAsync(uow, planId, ct);
        var transactions = await uow.Investments.GetTransactionsAsync(plan.DepotId, ct);
        var skipped = (await uow.Investments.GetSavingsPlanSkipsAsync(plan.DepotId, ct)).Where(s => s.SavingsPlanId == planId).Select(s => s.DueDate).ToHashSet();
        var ids = SavingsPlanExecutions.Open(plan, transactions, skipped, today).Select(e => e.SuggestedTransactionId).OfType<int>().ToHashSet();
        foreach (var transaction in transactions.Where(t => ids.Contains(t.Id)))
        {
            transaction.SavingsPlanId = plan.Id;
        }
        await uow.SaveChangesAsync(ct);
        return ids.Count;
    }

    /// <summary>Markiert einen Termin als „nicht ausgeführt“ bzw. nimmt die Markierung zurück.</summary>
    public async Task SetSkippedAsync(int planId, DateOnly due, bool skipped, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var plan = await FindPlanAsync(uow, planId, ct);
        var existing = (await uow.Investments.GetSavingsPlanSkipsAsync(plan.DepotId, ct)).FirstOrDefault(s => s.SavingsPlanId == planId && s.DueDate == due);
        if (skipped && existing is null)
        {
            uow.Investments.AddSavingsPlanSkip(new SavingsPlanSkip { SavingsPlanId = planId, DueDate = due });
        }
        else if (!skipped && existing is not null)
        {
            uow.Investments.RemoveSavingsPlanSkip(existing);
        }
        await uow.SaveChangesAsync(ct);
    }

    private static async Task<SavingsPlan> FindPlanAsync(IUnitOfWork uow, int planId, CancellationToken ct) =>
        await uow.Investments.FindSavingsPlanAsync(planId, ct) ?? throw new DomainException("Der Sparplan existiert nicht mehr.");

    public async Task<int> SaveAsync(SavingsPlanDraft draft, CancellationToken ct = default)
    {
        if (draft.Amount <= 0)
        {
            throw new DomainException("Bitte einen Sparbetrag größer 0 angeben.");
        }
        if (draft.DayOfMonth is < 1 or > 31)
        {
            throw new DomainException("Der Ausführungstag muss zwischen 1 und 31 liegen.");
        }

        await using var uow = uowFactory.Create();
        _ = await uow.Investments.FindSecurityAsync(draft.SecurityId, ct) ?? throw new DomainException("Bitte ein Wertpapier auswählen.");
        var plan = draft.Id is { } id
            ? await uow.Investments.FindSavingsPlanAsync(id, ct) ?? throw new DomainException("Der Sparplan existiert nicht mehr.")
            : new SavingsPlan();
        plan.DepotId = draft.DepotId;
        plan.SecurityId = draft.SecurityId;
        plan.Amount = draft.Amount;
        plan.Interval = draft.Interval;
        plan.DayOfMonth = draft.DayOfMonth;
        plan.StartDate = draft.StartDate;
        plan.EndDate = draft.EndDate;
        plan.IsActive = draft.IsActive;
        if (draft.Id is null)
        {
            uow.Investments.AddSavingsPlan(plan);
        }
        await uow.SaveChangesAsync(ct);
        return plan.Id;
    }

    /// <summary>Sparpläne (eines Depots oder aller) zur Auswahl im Transaktionsdialog.</summary>
    public async Task<IReadOnlyList<SavingsPlan>> GetPlansAsync(int? depotId = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.GetSavingsPlansAsync(depotId, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindSavingsPlanAsync(id, ct) is { } plan)
        {
            uow.Investments.RemoveSavingsPlan(plan);
            await uow.SaveChangesAsync(ct);
        }
    }

    /// <summary>Freistellungsaufträge eines Jahres je Bank (mit Depot) samt Verbrauch laut erfassten Abrechnungen.</summary>
    public async Task<IReadOnlyList<TaxExemptionView>> GetExemptionsAsync(int year, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var depots = await uow.Investments.GetDepotsAsync(includeArchived: true, ct);
        var orders = await uow.Investments.GetExemptionOrdersAsync(year, ct);
        return TaxExemptions.Summarize(depots, orders, await uow.Investments.GetTransactionsAsync(ct: ct), year);
    }

    public async Task SaveExemptionAsync(int bankId, int year, decimal amount, CancellationToken ct = default)
    {
        if (amount < 0)
        {
            throw new DomainException("Der Freistellungsauftrag darf nicht negativ sein.");
        }
        await using var uow = uowFactory.Create();
        var order = (await uow.Investments.GetExemptionOrdersAsync(year, ct)).FirstOrDefault(o => o.BankId == bankId);
        if (order is null)
        {
            order = new TaxExemptionOrder { BankId = bankId, Year = year };
            uow.Investments.AddExemptionOrder(order);
        }
        order.Amount = amount;
        await uow.SaveChangesAsync(ct);
    }
}
