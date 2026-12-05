using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Rules;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Rules;

namespace MoneyPenny.App.ViewModels;

public sealed record RuleRow(CategoryRule Rule, int Position, string ConditionsText, string CategoryPath, string? CategoryColor, string AccountText)
{
    public string Name => Rule.Name;
    public bool IsActive => Rule.IsActive;
}

public sealed partial class RulesViewModel(
    RuleService rules,
    CategoryService categories,
    LookupService lookup,
    TransactionService transactions,
    EditorLauncher editors,
    AppNavigator navigator,
    DialogService dialogs) : PageViewModel(dialogs)
{
    private IReadOnlyList<RuleRow> _all = [];

    public ObservableCollection<RuleRow> Rows { get; } = [];

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    partial void OnSearchTextChanged(string? value) => ApplySearch();

    protected override async Task LoadAsync()
    {
        var hierarchy = await categories.GetHierarchyAsync();
        var accounts = (await lookup.GetAccountsAsync(includeArchived: true)).ToDictionary(a => a.Id!.Value, a => a.Name);
        var list = await rules.GetAllAsync();

        _all = list.Select((r, i) => new RuleRow(
            r,
            i + 1,
            string.Join("  und  ", r.Conditions.Select(DisplayNames.Describe)),
            hierarchy.Find(r.CategoryId) is not null ? hierarchy.PathOf(r.CategoryId) : "?",
            hierarchy.Find(r.CategoryId) is not null ? hierarchy.ColorOf(r.CategoryId) : null,
            r.AccountId is { } id && accounts.TryGetValue(id, out var name) ? name : "Alle Konten")).ToList();
        IsEmpty = _all.Count == 0;
        ApplySearch();
    }

    [RelayCommand]
    private Task NewRuleAsync() => EditRuleAsync(null);

    [RelayCommand]
    private async Task EditAsync(RuleRow? row)
    {
        if (row is not null)
        {
            await EditRuleAsync(row.Rule);
        }
    }

    private async Task EditRuleAsync(CategoryRule? rule)
    {
        if (await editors.EditRuleAsync(rule) is not { AppliedIds: var appliedIds })
        {
            return;
        }
        await RunAsync(LoadAsync);
        Dialogs.ShowSuccess(RuleMessages.Saved(appliedIds.Count),
            appliedIds.Count == 0 ? null : navigator.ShowTransactionsAction(appliedIds, RuleMessages.HistoryText(appliedIds.Count)));
    }

    [RelayCommand]
    private async Task ToggleActiveAsync(RuleRow row)
    {
        var r = row.Rule;
        await RunAsync(async () =>
        {
            await rules.SaveAsync(new RuleDraft(r.Id, r.Name, r.CategoryId, r.AccountId, !r.IsActive,
                r.Conditions.Select(c => new RuleConditionDraft(c.Field, c.Operator, c.Text, c.AmountFrom, c.AmountTo)).ToList()));
            await LoadAsync();
        });
    }

    [RelayCommand]
    private Task MoveUpAsync(RuleRow row) => RunAsync(async () =>
    {
        await rules.MoveAsync(row.Rule.Id, -1);
        await LoadAsync();
    });

    [RelayCommand]
    private Task MoveDownAsync(RuleRow row) => RunAsync(async () =>
    {
        await rules.MoveAsync(row.Rule.Id, +1);
        await LoadAsync();
    });

    [RelayCommand]
    private async Task DeleteAsync(RuleRow row)
    {
        if (await Dialogs.ConfirmAsync("Regel löschen", $"Regel „{row.Name}“ löschen? Bereits zugeordnete Buchungen bleiben unverändert.",
                "_Löschen", destructive: true))
        {
            await RunAsync(async () =>
            {
                await rules.DeleteAsync(row.Rule.Id);
                await LoadAsync();
            });
        }
    }

    [RelayCommand]
    private Task ApplyNowAsync() => RunAsync(async () =>
    {
        var ids = await transactions.ApplyRulesToUncategorizedAsync();
        if (ids.Count == 0)
        {
            Dialogs.ShowSuccess("Keine unkategorisierte Buchung passt zu den Regeln.");
        }
        else
        {
            Dialogs.ShowSuccess($"{ids.Count} Buchung(en) automatisch kategorisiert.",
                navigator.ShowTransactionsAction(ids, $"{ids.Count} per Regel kategorisierte Buchung(en) von {DateTime.Now:HH:mm} Uhr"));
        }
    });

    private void ApplySearch()
    {
        var term = SearchText?.Trim();
        Rows.Clear();
        foreach (var row in _all.Where(r => string.IsNullOrEmpty(term)
                                            || r.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                                            || r.ConditionsText.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                                            || r.CategoryPath.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
        {
            Rows.Add(row);
        }
    }
}
