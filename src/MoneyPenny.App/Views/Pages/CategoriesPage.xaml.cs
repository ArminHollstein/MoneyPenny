using System.Windows;
using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class CategoriesPage
{
    private readonly CategoriesViewModel _viewModel;

    public CategoriesPage(CategoriesViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    // TreeView.SelectedItem ist nicht bindbar; zwei Bäume (Ausgaben/Einnahmen) teilen sich eine Auswahl.
    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not CategoryNodeViewModel node)
        {
            return;
        }
        var otherTree = ReferenceEquals(sender, ExpenseTree) ? IncomeTree : ExpenseTree;
        if (otherTree.SelectedItem is CategoryNodeViewModel other)
        {
            other.IsSelected = false;
        }
        _viewModel.Selected = node;
    }
}
