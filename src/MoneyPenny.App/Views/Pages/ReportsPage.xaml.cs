using MoneyPenny.App.ViewModels.Reports;

namespace MoneyPenny.App.Views.Pages;

public partial class ReportsPage
{
    public ReportsPage(ReportsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
