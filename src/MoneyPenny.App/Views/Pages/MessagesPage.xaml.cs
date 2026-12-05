using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views.Pages;

public partial class MessagesPage
{
    public MessagesPage(MessagesViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
