using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Eine Kategorie für mehrere markierte Buchungen auf einmal – „Keine Kategorie“ entfernt sie.</summary>
public sealed partial class CategoryAssignViewModel(TransactionService transactions, LookupService lookup) : EditorViewModel
{
    private IReadOnlyCollection<int> _ids = [];

    public override string Title => "Kategorie zuordnen";
    public override string SaveButtonText => "_Zuordnen";
    public override double DialogWidth => 460;

    public List<CategoryOption> Categories { get; } = [];

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    public string Message => _ids.Count == 1 ? "1 Buchung ist markiert." : $"{_ids.Count} Buchungen sind markiert.";

    /// <summary>Nach dem Speichern: geänderte und übersprungene Buchungen.</summary>
    public CategoryAssignmentResult? Result { get; private set; }

    public async Task InitializeAsync(IReadOnlyCollection<int> ids)
    {
        _ids = ids;
        Categories.Add(LookupService.NoCategory);
        Categories.AddRange(await lookup.GetCategoriesAsync());
        OnPropertyChanged(nameof(Message));
    }

    protected override async Task SaveCoreAsync()
    {
        if (SelectedCategory is null)
        {
            throw new DomainException("Bitte eine Kategorie wählen.");
        }
        Result = await transactions.AssignCategoryAsync(_ids, SelectedCategory.Id);
    }
}
