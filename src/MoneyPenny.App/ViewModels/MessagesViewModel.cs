using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;

namespace MoneyPenny.App.ViewModels;

/// <summary>Meldungsverlauf der laufenden Sitzung; beim Öffnen gelten alle Meldungen als gelesen.</summary>
public sealed partial class MessagesViewModel(MessageLog messages, DialogService dialogs) : PageViewModel(dialogs)
{
    public ObservableCollection<AppMessage> Entries => messages.Entries;

    protected override Task LoadAsync()
    {
        messages.MarkAllRead();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Clear() => messages.Clear();

    [RelayCommand]
    private Task RunActionAsync(AppMessage message) => message.Action is { } action ? RunAsync(action.Execute) : Task.CompletedTask;
}
