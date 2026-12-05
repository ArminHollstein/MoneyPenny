using System.Collections;
using System.Windows;
using MoneyPenny.Application.Navigation;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Abstractions.Controls;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.Infrastructure;

/// <summary>
/// Führt den Verlauf der besuchten Seiten für die Breadcrumb-Leiste: sichert beim Verlassen den Filterstand der Seite und
/// stellt ihn beim Zurückspringen wieder her. Hakt an der <see cref="NavigationView"/> ein, damit Menüklicks und Sprünge
/// über <see cref="INavigationService"/> (z. B. aus dem <see cref="AppNavigator"/>) gleichermaßen erfasst werden.
/// </summary>
public sealed class HistoryNavigator(NavigationHistory history, INavigationService navigation, INavigationViewPageProvider pages)
{
    private readonly Dictionary<Type, string> _titles = [];
    private FrameworkElement? _currentPage;
    private bool _jumping;

    public NavigationHistory History => history;

    /// <summary>Vor der ersten Navigation aufrufen, sonst fehlt die Startseite im Verlauf.</summary>
    public void Attach(NavigationView view)
    {
        CollectTitles(view.MenuItems);
        CollectTitles(view.FooterMenuItems);
        view.Navigating += OnNavigating;
        view.Navigated += OnNavigated;
    }

    public Task JumpToAsync(int index) =>
        index == history.Entries.Count - 1 ? Task.CompletedTask : ShowAsync(history.JumpTo(index));

    public Task BackAsync() => history.Back() is { } entry ? ShowAsync(entry) : Task.CompletedTask;

    /// <summary>
    /// Der Snapshot wird vor dem Seitenwechsel eingespielt, damit das Laden der Seite (<c>LoadAsync</c>) schon mit dem
    /// wiederhergestellten Stand arbeitet.
    /// </summary>
    private async Task ShowAsync(NavigationEntry entry)
    {
        var target = pages.GetPage(entry.PageType) as FrameworkElement;
        if (entry.Snapshot is { } snapshot && target?.DataContext is IFilterState state)
        {
            state.Restore(snapshot);
        }

        if (ReferenceEquals(target, _currentPage))
        {
            await ReloadAsync(target);
            return;
        }

        _jumping = true;
        try
        {
            navigation.Navigate(entry.PageType);
        }
        finally
        {
            _jumping = false;
        }
    }

    /// <summary>WPF-UI navigiert nicht erneut zur angezeigten Seite; ihr Laden muss daher direkt angestoßen werden.</summary>
    private static Task ReloadAsync(FrameworkElement? page) =>
        page?.DataContext is INavigationAware aware ? aware.OnNavigatedToAsync() : Task.CompletedTask;

    private void OnNavigating(NavigationView sender, NavigatingCancelEventArgs e)
    {
        if (!_jumping && _currentPage?.DataContext is IFilterState state)
        {
            history.SaveCurrent(state.Capture());
        }
    }

    private void OnNavigated(NavigationView sender, NavigatedEventArgs e)
    {
        _currentPage = e.Page as FrameworkElement;
        var pageType = e.Page.GetType();
        history.Visit(pageType, _titles.GetValueOrDefault(pageType, pageType.Name));
    }

    private void CollectTitles(IList items)
    {
        foreach (var item in items.OfType<NavigationViewItem>())
        {
            if (item is { TargetPageType: { } pageType, Content: string title })
            {
                _titles[pageType] = title;
            }
        }
    }
}
