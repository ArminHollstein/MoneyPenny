using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class BankEditorViewModel(BankService banks) : EditorViewModel
{
    private int? _id;

    public override string Title => _id is null ? "Neue Bank" : "Bank bearbeiten";
    public override double DialogWidth => 420;

    public IReadOnlyList<string> Colors => ColorPalette.Colors;

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string? Bic { get; set; }

    [ObservableProperty]
    public partial string? SelectedColor { get; set; }

    public void Initialize(Bank? bank)
    {
        _id = bank?.Id;
        Name = bank?.Name ?? "";
        Bic = bank?.Bic;
        SelectedColor = bank?.Color ?? Colors[0];
        OnPropertyChanged(nameof(Title));
    }

    protected override Task SaveCoreAsync() => banks.SaveAsync(new BankDraft(_id, Name, Bic, SelectedColor));
}
