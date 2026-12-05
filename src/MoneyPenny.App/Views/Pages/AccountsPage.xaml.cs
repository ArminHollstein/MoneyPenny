using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class AccountsPage
{
    public AccountsPage(AccountsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
