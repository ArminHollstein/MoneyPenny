using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MoneyPenny.Application.Transactions.Search;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Vorschlagsliste unter einer Such-TextBox: öffnet sich beim Tippen, wenn <see cref="SearchCompletion"/> etwas vorschlägt,
/// sowie mit Strg+Leertaste. ↑/↓ wählen, Tab/Enter übernehmen, Esc schließt. Der Fokus bleibt immer in der TextBox.
/// </summary>
internal sealed class SearchCompletionSession
{
    private const string ItemTemplateKey = "SearchCompletionItemTemplate";

    private readonly TextBox _box;
    private readonly Func<ISearchCompletionData?> _data;
    private readonly ListBox _list;
    private readonly Popup _popup;
    private SearchCompletionResult _result = SearchCompletionResult.None;
    private bool _refreshQueued;
    private Window? _window;

    public SearchCompletionSession(TextBox box, Func<ISearchCompletionData?> data)
    {
        _box = box;
        _data = data;
        _list = CreateList(box);
        _popup = CreatePopup(box, _list);

        _box.TextChanged += OnTextChanged;
        _box.PreviewKeyDown += OnPreviewKeyDown;
        _box.PreviewMouseDown += OnBoxMouseDown;
        _box.LostKeyboardFocus += OnLostKeyboardFocus;
        _box.Loaded += OnLoaded;
        _box.Unloaded += OnUnloaded;
        _list.PreviewMouseLeftButtonUp += OnListClick;
        if (_box.IsLoaded)
        {
            AttachWindow();
        }
    }

    public void Detach()
    {
        Close();
        _box.TextChanged -= OnTextChanged;
        _box.PreviewKeyDown -= OnPreviewKeyDown;
        _box.PreviewMouseDown -= OnBoxMouseDown;
        _box.LostKeyboardFocus -= OnLostKeyboardFocus;
        _box.Loaded -= OnLoaded;
        _box.Unloaded -= OnUnloaded;
        _list.PreviewMouseLeftButtonUp -= OnListClick;
        DetachWindow();
    }

    // ----- Aufbau -----

    private static ListBox CreateList(TextBox box)
    {
        var itemStyle = new Style(typeof(ListBoxItem), box.TryFindResource("DefaultListBoxItemStyle") as Style);
        itemStyle.Setters.Add(new Setter(UIElement.FocusableProperty, false));
        var list = new ListBox
        {
            Focusable = false,
            MinWidth = 320,
            MaxWidth = 640,
            MaxHeight = 320,
            Background = null,
            BorderThickness = new Thickness(0),
            ItemTemplate = box.TryFindResource(ItemTemplateKey) as DataTemplate,
            ItemContainerStyle = itemStyle,
        };
        Grid.SetIsSharedSizeScope(list, true);
        return list;
    }

    private static Popup CreatePopup(TextBox box, ListBox list)
    {
        var border = new Border
        {
            Margin = new Thickness(8),
            Padding = new Thickness(4),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Effect = new DropShadowEffect { BlurRadius = 12, Opacity = 0.3, ShadowDepth = 3 },
            Child = list,
        };
        border.SetResourceReference(Border.BackgroundProperty, "ApplicationBackgroundBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        return new Popup
        {
            AllowsTransparency = true,
            Focusable = false,
            Placement = PlacementMode.Bottom,
            PlacementTarget = box,
            StaysOpen = true,
            Child = border,
        };
    }

    // ----- Ereignisse -----

    /// <summary>Erst nach dem Tippen auswerten: Während <c>TextChanged</c> steht der Cursor noch nicht sicher an der neuen Stelle.</summary>
    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_refreshQueued)
        {
            return;
        }
        _refreshQueued = true;
        _box.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            _refreshQueued = false;
            Refresh(requested: false);
        });
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Refresh(requested: true);
            e.Handled = true;
            return;
        }
        if (!_popup.IsOpen)
        {
            return;
        }
        e.Handled = HandleListKey(e.Key);
    }

    /// <summary>Tasten bei offener Liste; <c>true</c>, wenn die Taste verbraucht ist.</summary>
    private bool HandleListKey(Key key)
    {
        switch (key)
        {
            case Key.Down:
                Move(1);
                return true;
            case Key.Up:
                Move(-1);
                return true;
            case Key.Enter:
            case Key.Tab when Keyboard.Modifiers == ModifierKeys.None:
                Accept(_list.SelectedItem as SearchCompletionItem ?? _result.Items[0]);
                return true;
            case Key.Escape:
                Close();
                return true;
            case Key.Left or Key.Right or Key.Home or Key.End:
                Close();
                return false;
            default:
                return false;
        }
    }

    private void OnListClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(_list, (DependencyObject)e.OriginalSource) is ListBoxItem { Content: SearchCompletionItem item })
        {
            Accept(item);
            e.Handled = true;
        }
    }

    private void OnBoxMouseDown(object sender, MouseButtonEventArgs e) => Close();

    private void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => Close();

    private void OnLoaded(object sender, RoutedEventArgs e) => AttachWindow();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Close();
        DetachWindow();
    }

    private void OnWindowChanged(object? sender, EventArgs e) => Close();

    /// <summary>Ein offenes Popup bliebe sonst beim Verschieben oder Wechseln des Fensters an alter Stelle stehen.</summary>
    private void AttachWindow()
    {
        DetachWindow();
        _window = Window.GetWindow(_box);
        if (_window is not null)
        {
            _window.Deactivated += OnWindowChanged;
            _window.LocationChanged += OnWindowChanged;
            _window.SizeChanged += OnWindowChanged;
        }
    }

    private void DetachWindow()
    {
        if (_window is not null)
        {
            _window.Deactivated -= OnWindowChanged;
            _window.LocationChanged -= OnWindowChanged;
            _window.SizeChanged -= OnWindowChanged;
            _window = null;
        }
    }

    // ----- Liste -----

    private void Refresh(bool requested)
    {
        if (!_box.IsKeyboardFocusWithin)
        {
            Close();
            return;
        }
        Show(SearchCompletion.Suggest(_box.Text, _box.CaretIndex, _data(), requested));
    }

    private void Show(SearchCompletionResult result)
    {
        if (!result.HasItems)
        {
            Close();
            return;
        }
        _result = result;
        _list.ItemsSource = result.Items;
        _list.SelectedIndex = 0;
        _list.ScrollIntoView(_list.SelectedItem);
        _popup.HorizontalOffset = OffsetOf(result.Start);
        _popup.IsOpen = true;
    }

    /// <summary>Liste unter dem Begriff, der ersetzt wird, statt am linken Rand des Suchfelds.</summary>
    private double OffsetOf(int charIndex)
    {
        var rect = _box.GetRectFromCharacterIndex(Math.Min(charIndex, _box.Text.Length));
        return rect.IsEmpty ? 0 : Math.Max(0, rect.Left - 12);
    }

    private void Move(int delta)
    {
        var count = _list.Items.Count;
        _list.SelectedIndex = (_list.SelectedIndex + delta + count) % count;
        _list.ScrollIntoView(_list.SelectedItem);
    }

    /// <summary>Über die Auswahl einsetzen statt <c>Text</c> zu setzen – so bleibt Strg+Z möglich.</summary>
    private void Accept(SearchCompletionItem item)
    {
        var (start, length) = (_result.Start, _result.Length);
        Close();
        if (start + length > _box.Text.Length)
        {
            return;
        }
        _box.Select(start, length);
        _box.SelectedText = item.InsertText;
        _box.CaretIndex = start + item.InsertText.Length;
    }

    private void Close()
    {
        _popup.IsOpen = false;
        _result = SearchCompletionResult.None;
    }
}
