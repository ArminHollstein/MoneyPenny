using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Rules;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Rules;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Vorbelegung, z. B. beim Anlegen einer Regel aus einer bestehenden Buchung. <paramref name="Counterparty"/> ist der Text
/// der ersten Bedingung: „enthält“ bei der Gegenseite, „gleich“ bei <see cref="RuleField.CounterpartyIban"/>.
/// <paramref name="AmountSign"/> ungleich 0 ergänzt eine zweite Bedingung: −1 „Betrag ≤ 0“ (nur Ausgaben), 1 „Betrag ≥ 0“ (nur Einnahmen).
/// </summary>
public sealed record RuleTemplate(string Name, int? CategoryId, string Counterparty, RuleField Field = RuleField.Counterparty, int AmountSign = 0);

public sealed partial class RuleEditorViewModel(RuleService rules, LookupService lookup) : EditorViewModel
{
    private int? _id;

    public override string Title => _id is null ? "Neue Regel" : "Regel bearbeiten";
    public override double DialogWidth => 680;

    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<AccountOption> Accounts { get; } = [];
    public ObservableCollection<RuleConditionViewModel> Conditions { get; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; } = true;

    [ObservableProperty]
    public partial string? MatchInfo { get; set; }

    public async Task InitializeAsync(CategoryRule? rule, RuleTemplate? template)
    {
        _id = rule?.Id;
        foreach (var category in await lookup.GetCategoriesAsync())
        {
            Categories.Add(category);
        }
        Accounts.Add(new AccountOption(null, "Alle Konten"));
        foreach (var account in await lookup.GetAccountsInUseAsync(rule?.AccountId))
        {
            Accounts.Add(account);
        }

        SelectedAccount = Accounts[0];
        if (rule is not null)
        {
            Name = rule.Name;
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == rule.CategoryId);
            SelectedAccount = Accounts.FirstOrDefault(a => a.Id == rule.AccountId) ?? Accounts[0];
            IsActive = rule.IsActive;
            foreach (var condition in rule.Conditions)
            {
                Conditions.Add(RuleConditionViewModel.From(condition));
            }
        }
        else
        {
            Name = template?.Name ?? "";
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == template?.CategoryId);
            foreach (var condition in ConditionsFor(template))
            {
                Conditions.Add(condition);
            }
        }
        OnPropertyChanged(nameof(Title));
    }

    internal static IEnumerable<RuleConditionViewModel> ConditionsFor(RuleTemplate? template)
    {
        yield return FirstCondition(template);
        if (template is { AmountSign: not 0 })
        {
            yield return SignCondition(template.AmountSign);
        }
    }

    private static RuleConditionViewModel SignCondition(int sign)
    {
        var condition = new RuleConditionViewModel { SelectedField = RuleConditionViewModel.Fields.First(f => f.Value == RuleField.Amount) };
        var op = sign < 0 ? RuleOperator.LessOrEqual : RuleOperator.GreaterOrEqual;
        condition.SelectedOperator = condition.Operators.First(o => o.Value == op);
        condition.AmountFromText = AmountParser.Format(0);
        return condition;
    }

    private static RuleConditionViewModel FirstCondition(RuleTemplate? template)
    {
        var condition = new RuleConditionViewModel { Text = template?.Counterparty };
        if (template is { Field: not RuleField.Counterparty })
        {
            condition.SelectedField = RuleConditionViewModel.Fields.First(f => f.Value == template.Field);
            condition.SelectedOperator = condition.Operators.First(o => o.Value == RuleOperator.Equals);
        }
        return condition;
    }

    [RelayCommand]
    private void AddCondition() => Conditions.Add(new RuleConditionViewModel());

    [RelayCommand]
    private void RemoveCondition(RuleConditionViewModel condition)
    {
        if (Conditions.Count > 1)
        {
            Conditions.Remove(condition);
        }
    }

    [RelayCommand]
    private async Task TestAsync()
    {
        try
        {
            MatchInfo = DescribeMatches(await rules.CountMatchesAsync(BuildDraft(requireCategory: false)));
            ErrorMessage = null;
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
        }
    }

    private string DescribeMatches(RuleMatchCount count)
    {
        if (count.Total == 0)
        {
            return "Die Regel trifft derzeit keine vorhandene Buchung.";
        }
        var total = count.Total == 1 ? "1 vorhandene Buchung" : $"{count.Total} vorhandene Buchungen";
        var open = count.Uncategorized == 0 ? "keine davon ohne Kategorie" : $"{count.Uncategorized} davon noch ohne Kategorie";
        var consequence = count.Uncategorized > 0 && IsActive ? " – diese werden beim Speichern zugeordnet" : "";
        return $"Die Regel trifft {total}, {open}{consequence}.";
    }

    /// <summary>Nach dem Speichern: die Buchungen, die die Regel sofort kategorisiert hat.</summary>
    public IReadOnlyList<int> AppliedIds { get; private set; } = [];

    /// <summary>Nach dem Speichern: Ergebnis für den Aufrufer (gespeicherte Zielkategorie und zugeordnete Buchungen).</summary>
    public RuleEditResult Result => new(_savedCategoryId, AppliedIds);

    private int _savedCategoryId;

    protected override async Task SaveCoreAsync()
    {
        var draft = BuildDraft(requireCategory: true);
        _id = await rules.SaveAsync(draft);
        _savedCategoryId = draft.CategoryId;
        AppliedIds = await rules.ApplyAsync(_id.Value);
    }

    private RuleDraft BuildDraft(bool requireCategory)
    {
        var categoryId = SelectedCategory?.Id;
        if (requireCategory && categoryId is null)
        {
            throw new DomainException("Bitte die Zielkategorie auswählen.");
        }
        var name = string.IsNullOrWhiteSpace(Name) ? Conditions.FirstOrDefault()?.Text ?? "" : Name;
        return new RuleDraft(_id, name, categoryId ?? 0, SelectedAccount?.Id, IsActive,
            Conditions.Select(c => c.ToDraft()).ToList());
    }
}

/// <summary>Ergebnis des Regel-Dialogs: gespeicherte Zielkategorie und die dabei kategorisierten Buchungen.</summary>
public sealed record RuleEditResult(int CategoryId, IReadOnlyList<int> AppliedIds);
