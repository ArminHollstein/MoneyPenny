using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Großansicht eines Bonbilds mit Zoom – nur zum Ansehen, ohne Speichern.</summary>
public sealed partial class ReceiptImageViewModel : EditorViewModel
{
    private string _title = "Kassenbon";

    public override string Title => _title;
    public override bool ShowSaveButton => false;
    public override string CancelButtonText => "_Schließen";
    public override double DialogWidth => 760;

    [ObservableProperty]
    public partial ImageSource? Image { get; set; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1;

    public void Initialize(ImageSource image, string? caption)
    {
        Image = image;
        _title = caption is null ? "Kassenbon" : $"Kassenbon – {caption}";
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void ResetZoom() => Zoom = 1;

    protected override Task SaveCoreAsync() => Task.CompletedTask;
}
