using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Basis für modale Bearbeitungsdialoge. Das <see cref="Views.EditorWindow"/> zeigt den Inhalt
/// über ein DataTemplate zum konkreten ViewModel-Typ und schließt sich nach erfolgreichem Speichern.
/// </summary>
public abstract partial class EditorViewModel : ObservableObject
{
    public event Action<bool>? CloseRequested;

    public abstract string Title { get; }
    public virtual string SaveButtonText => "_Speichern";

    /// <summary>Text des Knopfs, der ohne Speichern schließt – „Schließen“ bei Dialogen, die nur etwas zeigen.</summary>
    public virtual string CancelButtonText => "_Abbrechen";

    /// <summary>Ohne Hauptaktion (z. B. wenn es nichts zuzuordnen gibt) bleibt nur „Abbrechen“ und ggf. die Nebenaktion.</summary>
    public virtual bool ShowSaveButton => true;

    /// <summary>Optionale Nebenaktion links in der Fußleiste (z. B. „Nicht ausgeführt“); schließt den Dialog wie Speichern.</summary>
    public virtual string? SecondaryButtonText => null;

    public virtual bool IsDestructive => false;
    public virtual double DialogWidth => 520;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsBusy { get; set; }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => RunAndCloseAsync(SaveCoreAsync);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SecondaryAsync() => RunAndCloseAsync(SecondaryCoreAsync);

    protected virtual Task SecondaryCoreAsync() => Task.CompletedTask;

    private async Task RunAndCloseAsync(Func<Task> action)
    {
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            await action();
            CloseRequested?.Invoke(true);
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    /// <summary>Schließt den Dialog von sich aus, z. B. wenn der bearbeitete Eintrag in einem anderen Dialog gelöscht wurde.</summary>
    protected void RequestClose(bool changed) => CloseRequested?.Invoke(changed);

    private bool CanSave() => !IsBusy;

    protected abstract Task SaveCoreAsync();
}
