using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Rules;

public sealed record RuleConditionDraft(RuleField Field, RuleOperator Operator, string? Text, decimal? AmountFrom, decimal? AmountTo);

public sealed record RuleDraft(int? Id, string Name, int CategoryId, int? AccountId, bool IsActive, IReadOnlyList<RuleConditionDraft> Conditions);

/// <param name="Total">Alle Buchungen, die die Regel trifft.</param>
/// <param name="Uncategorized">Davon die, die eine Regel kategorisieren darf (noch ohne Kategorie, nicht aufgeteilt).</param>
public readonly record struct RuleMatchCount(int Total, int Uncategorized);

public sealed class RuleService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<CategoryRule>> GetAllAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Rules.GetAllAsync(ct)).OrderBy(r => r.Priority).ThenBy(r => r.Id).ToList();
    }

    public async Task<int> SaveAsync(RuleDraft draft, CancellationToken ct = default)
    {
        Validate(draft);

        await using var uow = uowFactory.Create();
        _ = await uow.Categories.FindAsync(draft.CategoryId, ct) ?? throw new DomainException("Bitte eine Kategorie auswählen.");

        CategoryRule rule;
        if (draft.Id is { } id)
        {
            rule = await uow.Rules.FindAsync(id, ct) ?? throw new DomainException("Die Regel existiert nicht mehr.");
        }
        else
        {
            var existing = await uow.Rules.GetAllAsync(ct);
            rule = new CategoryRule { Priority = existing.Count == 0 ? 1 : existing.Max(r => r.Priority) + 1 };
            uow.Rules.Add(rule);
        }

        rule.Name = draft.Name.Trim();
        rule.CategoryId = draft.CategoryId;
        rule.AccountId = draft.AccountId;
        rule.IsActive = draft.IsActive;
        rule.Conditions.Clear();
        rule.Conditions.AddRange(draft.Conditions.Select(ToCondition));

        await uow.SaveChangesAsync(ct);
        return rule.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Rules.FindAsync(id, ct) is { } rule)
        {
            uow.Rules.Remove(rule);
            await uow.SaveChangesAsync(ct);
        }
    }

    /// <summary>Verschiebt eine Regel in der Prüfreihenfolge um eine Position nach oben (-1) oder unten (+1).</summary>
    public async Task MoveAsync(int id, int direction, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var rules = (await uow.Rules.GetAllAsync(ct)).OrderBy(r => r.Priority).ThenBy(r => r.Id).ToList();
        var index = rules.FindIndex(r => r.Id == id);
        var target = index + Math.Sign(direction);
        if (index < 0 || target < 0 || target >= rules.Count)
        {
            return;
        }

        (rules[index], rules[target]) = (rules[target], rules[index]);
        for (var i = 0; i < rules.Count; i++)
        {
            rules[i].Priority = i + 1;
        }
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Wendet nur diese Regel auf alle unkategorisierten regulären Buchungen an (Prioritäten anderer Regeln spielen dabei keine
    /// Rolle) und liefert die kategorisierten Buchungen. Inaktive Regeln ändern nichts.
    /// </summary>
    public async Task<IReadOnlyList<int>> ApplyAsync(int ruleId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var rule = await uow.Rules.FindAsync(ruleId, ct) ?? throw new DomainException("Die Regel existiert nicht mehr.");
        var engine = new CategoryRuleEngine([rule]);
        var categorized = (await uow.Transactions.GetUncategorizedRegularAsync(ct)).Where(engine.TryCategorize).ToList();
        await uow.SaveChangesAsync(ct);
        return categorized.Select(t => t.Id).ToList();
    }

    /// <summary>Zählt, wie viele vorhandene reguläre Buchungen die Regel treffen würde und wie viele davon noch keine Kategorie haben.</summary>
    public async Task<RuleMatchCount> CountMatchesAsync(RuleDraft draft, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var rule = new CategoryRule { AccountId = draft.AccountId, Conditions = [.. draft.Conditions.Select(ToCondition)] };
        var transactions = await uow.Transactions.QueryAsync(draft.AccountId, DateRange.All, ct);
        var matching = transactions.Where(t => t.Kind == TransactionKind.Regular && CategoryRuleEngine.Matches(rule, t)).ToList();
        return new RuleMatchCount(matching.Count, matching.Count(CategoryRuleEngine.CanBeCategorized));
    }

    private static RuleCondition ToCondition(RuleConditionDraft d) => new()
    {
        Field = d.Field,
        Operator = d.Operator,
        Text = d.Field == RuleField.Amount ? null : d.Text?.Trim(),
        AmountFrom = d.Field == RuleField.Amount ? d.AmountFrom : null,
        AmountTo = d.Field == RuleField.Amount && d.Operator == RuleOperator.Between ? d.AmountTo : null,
    };

    private static void Validate(RuleDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException("Bitte einen Namen für die Regel angeben.");
        }
        if (draft.Conditions.Count == 0)
        {
            throw new DomainException("Eine Regel braucht mindestens eine Bedingung.");
        }

        foreach (var c in draft.Conditions)
        {
            if (!c.Operator.AppliesTo(c.Field))
            {
                throw new DomainException("Der Vergleich passt nicht zum gewählten Feld.");
            }
            if (c.Field == RuleField.Amount)
            {
                if (c.AmountFrom is null || (c.Operator == RuleOperator.Between && c.AmountTo is null))
                {
                    throw new DomainException("Bitte bei Betragsbedingungen alle Beträge angeben.");
                }
            }
            else if (string.IsNullOrWhiteSpace(c.Text))
            {
                throw new DomainException("Bitte bei Textbedingungen einen Suchtext angeben.");
            }
            else if (c.Operator == RuleOperator.Regex && !CategoryRuleEngine.IsValidRegex(c.Text))
            {
                throw new DomainException($"„{c.Text}“ ist kein gültiger regulärer Ausdruck.");
            }
        }
    }
}
