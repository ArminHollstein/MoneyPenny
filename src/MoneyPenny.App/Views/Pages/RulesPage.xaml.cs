using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class RulesPage
{
    public RulesPage(RulesViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
