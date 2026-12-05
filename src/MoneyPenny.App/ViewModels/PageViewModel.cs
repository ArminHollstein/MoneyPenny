using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Common;
using Wpf.Ui.Abstractions.Controls;

namespace MoneyPenny.App.ViewModels;

/// <summary>Basis für Seiten: lädt beim Anzeigen neu und zeigt fachliche Fehler als Snackbar.</summary>
public abstract partial class PageViewModel(DialogService dialogs) : ObservableObject, INavigationAware
{
    protected DialogService Dialogs { get; } = dialogs;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    public Task OnNavigatedToAsync() => RunAsync(LoadAsync);

    public Task OnNavigatedFromAsync() => Task.CompletedTask;

    protected abstract Task LoadAsync();

    protected async Task RunAsync(Func<Task> action)
    {
        IsLoading = true;
        try
        {
            await action();
        }
        catch (DomainException e)
        {
            Dialogs.ShowError(e.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }
}
