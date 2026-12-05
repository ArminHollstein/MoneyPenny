using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Investments;

namespace MoneyPenny.App.Views.Pages;

public partial class DepotsPage
{
    private readonly ImportFileRouter _files;

    public DepotsPage(DepotsViewModel viewModel, ImportFileRouter files)
    {
        _files = files;
        DataContext = viewModel;
        InitializeComponent();
    }

    /// <summary>Auswahl in einer der Tabellen gilt für die ganze Seite; die anderen Tabellen folgen über die Bindung.</summary>
    private void OnPositionSelected(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.OfType<PositionView>().FirstOrDefault() is { } position)
        {
            ((DepotsViewModel)DataContext).SelectedPosition = position;
        }
    }

    /// <summary>Die Tabellen scrollen nicht selbst – das Mausrad gehört der umgebenden Liste.</summary>
    private void OnPositionsMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        ((UIElement)((FrameworkElement)sender).Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender,
        });
    }

    private void OnDragOver(object sender, DragEventArgs e) => FileDrop.OnDragOver(e);

    private async void OnDrop(object sender, DragEventArgs e) => await FileDrop.OpenAsync(e, _files);
}
