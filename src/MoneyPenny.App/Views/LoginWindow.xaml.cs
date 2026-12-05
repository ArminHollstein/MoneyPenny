using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Views;

public partial class LoginWindow
{
    public LoginWindow(LoginViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        viewModel.Unlocked += () => DialogResult = true;
        InitializeComponent();
        // Hello-Dialog erst zeigen, wenn das Fenster steht – sonst erscheint er hinter dem noch unsichtbaren Fenster.
        ContentRendered += async (_, _) =>
        {
            Activate();
            await viewModel.StartAsync();
        };
    }

    public LoginViewModel ViewModel { get; }
}
