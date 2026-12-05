using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class ArticlesPage
{
    public ArticlesPage(ArticlesViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
