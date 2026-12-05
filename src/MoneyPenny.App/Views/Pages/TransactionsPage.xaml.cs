using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class TransactionsPage
{
    public TransactionsPage(TransactionsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
