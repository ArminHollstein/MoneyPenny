using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MoneyPenny.App.Controls;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.App.Views.Pages;
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.Views;

public partial class MainWindow
{
    private static readonly Dictionary<string, Type> PagesByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dashboard"] = typeof(DashboardPage),
        ["konten"] = typeof(AccountsPage),
        ["depots"] = typeof(DepotsPage),
        ["buchungen"] = typeof(TransactionsPage),
        ["auswertungen"] = typeof(ReportsPage),
        ["import"] = typeof(ImportPage),
        ["kategorien"] = typeof(CategoriesPage),
        ["artikel"] = typeof(ArticlesPage),
        ["regeln"] = typeof(RulesPage),
        ["einstellungen"] = typeof(SettingsPage),
        ["meldungen"] = typeof(MessagesPage),
    };

    private readonly DialogService _dialogs;

    public MainWindow(INavigationService navigation, ISnackbarService snackbar, PageProvider pages, StartupOptions options, ImportFileRouter files,
        MessageLog messages, HistoryNavigator history, DialogService dialogs)
    {
        _dialogs = dialogs;
        InitializeComponent();
        ShowUnreadMessages(messages);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F1 && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                OnHelpClick(this, e);
            }
        };

        RootNavigation.SetPageProviderService(pages);
        navigation.SetNavigationControl(RootNavigation);
        history.Attach(RootNavigation);
        ShowHistory(history);
        snackbar.SetSnackbarPresenter(SnackbarPresenter);

        var startPage = options.StartPage is { } name && PagesByName.TryGetValue(name, out var type) ? type : typeof(DashboardPage);
        Loaded += async (_, _) =>
        {
            RootNavigation.ApplyTemplate();
            if (FindDescendant<NavigationViewContentPresenter>(RootNavigation) is { } presenter)
            {
                presenter.Navigated += (_, _) =>
                {
                    DisableOuterScrolling(presenter);
                    FocusSearchField(presenter);
                };
            }
            RootNavigation.Navigate(startPage);
            if (options.OpenFiles is { Count: > 0 } openFiles)
            {
                await files.OpenAsync(openFiles);
            }
        };
    }

    /// <summary>„Hilfe“ in der Navigation ist keine Seite, sondern öffnet die Bedienungsanleitung als PDF.</summary>
    private void OnHelpClick(object sender, RoutedEventArgs e)
    {
        if (!UserManual.TryOpen())
        {
            _dialogs.ShowInfo("Bedienungsanleitung nicht gefunden",
                $@"{UserManual.FileName} liegt nur der installierten Version bei (erzeugt von build\publish.ps1). " +
                @"Im Quellcode steht sie unter docs\Bedienungsanleitung.md.");
        }
    }

    /// <summary>Nach jedem Seitenwechsel steht der Cursor im Suchfeld der Seite – erst nach dem Layout, vorher ist es nicht sichtbar.</summary>
    private void FocusSearchField(NavigationViewContentPresenter presenter) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (presenter.Content is DependencyObject page)
            {
                InitialFocus.FocusMarked(page);
            }
        });

    /// <summary>Breadcrumb-Leiste, Alt+← und Maus-Zurücktaste: alle springen über <see cref="HistoryNavigator"/> zurück.</summary>
    private void ShowHistory(HistoryNavigator navigator)
    {
        // BreadcrumbBar setzt beim Loaded IsLast am Container des letzten Eintrags ohne Null-Prüfung; eine ausgeblendete
        // Leiste hat keine Container. Deshalb bekommt sie erst Einträge, wenn sie sichtbar ist.
        void Update()
        {
            var canGoBack = navigator.History.CanGoBack;
            HistoryBar.ItemsSource = canGoBack ? navigator.History.Entries.Select(entry => new Crumb(entry.Title)).ToList() : null;
            HistoryBar.Visibility = canGoBack ? Visibility.Visible : Visibility.Collapsed;
        }
        navigator.History.Changed += (_, _) => Update();
        HistoryBar.ItemClicked += async (_, e) => await navigator.JumpToAsync(e.Index);

        PreviewKeyDown += async (_, e) =>
        {
            if (e.SystemKey == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt)
            {
                e.Handled = true;
                await navigator.BackAsync();
            }
        };
        PreviewMouseDown += async (_, e) =>
        {
            if (e.ChangedButton == MouseButton.XButton1)
            {
                e.Handled = true;
                await navigator.BackAsync();
            }
        };
        Update();
    }

    /// <summary>
    /// Eintrag der Breadcrumb-Leiste. Bewusst eine Klasse mit Referenzgleichheit: BreadcrumbBar sucht Container über
    /// <c>ContainerFromItem</c>, bei gleichen Titeln (Buchungen › Auswertungen › Buchungen) träfe es sonst den ersten.
    /// </summary>
    private sealed class Crumb(string title)
    {
        public string Title { get; } = title;
    }

    /// <summary>Zähler an der Glocke: Anzahl ungelesener Meldungen, ausgeblendet bei 0.</summary>
    private void ShowUnreadMessages(MessageLog messages)
    {
        void Update()
        {
            MessagesBadge.Value = messages.UnreadCount > 99 ? "99+" : messages.UnreadCount.ToString();
            MessagesBadge.Visibility = messages.HasUnread ? Visibility.Visible : Visibility.Collapsed;
        }
        messages.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MessageLog.UnreadCount))
            {
                Update();
            }
        };
        Update();
    }

    /// <summary>
    /// Die NavigationView von WPF-UI legt jede Seite in einen eigenen ScrollViewer; Seiten bekommen dadurch
    /// unbegrenzte Höhe und feste Leisten (Summen, Import-Button) rutschen aus dem Bild. Alle MoneyPenny-Seiten
    /// scrollen selbst, deshalb wird der äußere Scrollbereich abgeschaltet.
    /// </summary>
    private static void DisableOuterScrolling(FrameworkElement presenter)
    {
        presenter.ApplyTemplate();
        if (FindTemplatedScrollViewer(presenter, presenter) is { } scrollViewer)
        {
            scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        }
    }

    private static T? FindDescendant<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if ((child as T ?? FindDescendant<T>(child)) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static ScrollViewer? FindTemplatedScrollViewer(DependencyObject node, FrameworkElement templatedParent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is ScrollViewer { TemplatedParent: var parent } scrollViewer && ReferenceEquals(parent, templatedParent))
            {
                return scrollViewer;
            }
            if (FindTemplatedScrollViewer(child, templatedParent) is { } found)
            {
                return found;
            }
        }
        return null;
    }
}
