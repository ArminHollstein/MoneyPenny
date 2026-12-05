using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Monatsbudget für eine Ausgabenkategorie; Unterkategorien zählen mit.</summary>
public sealed partial class BudgetEditorViewModel(BudgetService budgets, LookupService lookup) : EditorViewModel
{
    private int? _id;

    public override string Title => _id is null ? "Neues Budget" : "Budget bearbeiten";
    public override double DialogWidth => 460;

    public List<CategoryOption> Categories { get; } = [];

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? ValidFrom { get; set; }

    [ObservableProperty]
    public partial DateTime? ValidTo { get; set; }

    public async Task InitializeAsync(int? budgetId, DateOnly month)
    {
        _id = budgetId;
        Categories.AddRange((await lookup.GetCategoriesAsync()).Where(c => c.Direction == CategoryDirection.Expense));
        ValidFrom = month.FirstOfMonth().ToDateTime();

        if (budgetId is { } id && await budgets.GetAsync(id) is { } budget)
        {
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == budget.CategoryId);
            AmountText = AmountParser.Format(budget.MonthlyAmount);
            ValidFrom = budget.ValidFrom.ToDateTime();
            ValidTo = budget.ValidTo?.ToDateTime();
        }
        OnPropertyChanged(nameof(Title));
    }

    protected override Task SaveCoreAsync() => budgets.SaveAsync(new BudgetDraft(
        _id,
        SelectedCategory?.Id ?? throw new DomainException("Bitte eine Kategorie auswählen."),
        AmountParser.ParseOrNull(AmountText) ?? throw new DomainException("Bitte einen gültigen Betrag angeben."),
        ValidFrom.ToDateOnly() ?? throw new DomainException("Bitte angeben, ab wann das Budget gilt."),
        ValidTo.ToDateOnly()));
}
