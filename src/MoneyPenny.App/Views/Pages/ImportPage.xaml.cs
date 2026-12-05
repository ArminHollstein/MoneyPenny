using System.Windows;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class ImportPage
{
    private readonly ImportFileRouter _files;

    public ImportPage(ImportViewModel viewModel, ImportFileRouter files)
    {
        _files = files;
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnDragOver(object sender, DragEventArgs e) => FileDrop.OnDragOver(e);

    private async void OnDrop(object sender, DragEventArgs e) => await FileDrop.OpenAsync(e, _files);
}
