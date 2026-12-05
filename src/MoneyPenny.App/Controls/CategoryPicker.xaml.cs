using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.Controls;

/// <summary>Eintrag der Klappliste: eingerückt mit Namen, beim Suchen mit vollem Pfad; <c>CanAddChild</c> zeigt das „+“ für Unterkategorien.</summary>
public sealed record CategoryPickerItem(CategoryOption Option, string Text, Thickness Indent, bool CanAddChild);

/// <summary>
/// Kategorie-Auswahl mit Suchfeld und "Neue Kategorie anlegen". Ersetzt die ComboBox, damit man bei vielen
/// Kategorien nicht scrollen muss und eine fehlende Kategorie direkt beim Zuordnen anlegen kann.
/// </summary>
public partial class CategoryPicker
{
    /// <summary>
    /// Legt eine Kategorie an (Vorschlag für Namen und Elternkategorie) und liefert sie oder <c>null</c> bei Abbruch.
    /// Wird beim Start gesetzt, weil das Steuerelement in DataTemplates ohne Zugriff auf die Dienste entsteht.
    /// </summary>
    public static Func<string, CategoryOption?, Task<CategoryOption?>>? CreateHandler { get; set; }

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(IEnumerable), typeof(CategoryPicker), new PropertyMetadata(null));

    public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.Register(
        nameof(SelectedItem), typeof(CategoryOption), typeof(CategoryPicker),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((CategoryPicker)d).UpdateSelectedText()));

    public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.Register(
        nameof(PlaceholderText), typeof(string), typeof(CategoryPicker),
        new PropertyMetadata(null, (d, _) => ((CategoryPicker)d).UpdateSelectedText()));

    public static readonly DependencyProperty AllowCreateProperty = DependencyProperty.Register(
        nameof(AllowCreate), typeof(bool), typeof(CategoryPicker), new PropertyMetadata(true));

    private const string DefaultHint = "Kategorie wählen. Unterkategorien sind eingerückt; im Suchfeld lässt sich die Liste filtern.";

    private readonly ObservableCollection<CategoryPickerItem> _visible = [];

    public CategoryPicker()
    {
        InitializeComponent();
        UseCallerToolTip();
        List.ItemsSource = _visible;
        DropDown.Opened += (_, _) => OnOpened();
        Filter.TextChanged += (_, _) => Refresh();
        Filter.PreviewKeyDown += OnFilterKeyDown;
        List.PreviewMouseLeftButtonUp += OnListClick;
        List.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { CommitHighlighted(); e.Handled = true; } };
        List.SelectionChanged += (_, _) => UpdateCreateButton();
        CreateButton.Click += async (_, _) => await CreateAsync(CurrentSuggestion());
        UpdateSelectedText();
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public CategoryOption? SelectedItem
    {
        get => (CategoryOption?)GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    /// <summary>Text, solange nichts gewählt ist; ohne Angabe „Kategorie wählen“ (z. B. „Unterschiedlich“ bei mehreren Buchungen).</summary>
    public string? PlaceholderText
    {
        get => (string?)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public bool AllowCreate
    {
        get => (bool)GetValue(AllowCreateProperty);
        set => SetValue(AllowCreateProperty, value);
    }

    private IEnumerable<CategoryOption> Options => ItemsSource?.OfType<CategoryOption>() ?? [];

    private void OnOpened()
    {
        DropDownBorder.MinWidth = Math.Max(Toggle.ActualWidth, 320);
        Filter.Text = "";
        Refresh();
        Filter.Focus();
        Keyboard.Focus(Filter);
    }

    private void Refresh()
    {
        var filter = Filter.Text.Trim();
        var canCreate = CanCreate;
        var matches = filter.Length == 0
            ? Options.Select(o => new CategoryPickerItem(o, o.Name, new Thickness(o.Indent, 0, 0, 0), canCreate && o.Id is not null))
            : Options.Where(o => Matches(o.Path, filter))
                .OrderByDescending(o => StartsWith(o.Name, filter))
                .Select(o => new CategoryPickerItem(o, o.Path, new Thickness(), canCreate && o.Id is not null));
        _visible.ReplaceWith(matches);

        List.SelectedItem = _visible.FirstOrDefault(i => filter.Length > 0 || i.Option == SelectedItem) ?? _visible.FirstOrDefault();
        if (List.SelectedItem is { } highlighted)
        {
            List.ScrollIntoView(highlighted);
        }
        NoMatch.Visibility = _visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CreateButton.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
        UpdateCreateButton();
    }

    private bool CanCreate => AllowCreate && CreateHandler is not null;

    private CategoryCreateSuggestion CurrentSuggestion() =>
        CategoryCreateSuggestion.From(Filter.Text, (List.SelectedItem as CategoryPickerItem)?.Option, Options);

    private void UpdateCreateButton() => CreateButton.Content = CurrentSuggestion().Label;

    /// <summary>Ohne Groß-/Kleinschreibung und Akzente, damit "gebuhr" auch "Gebühren" findet.</summary>
    private static bool Matches(string text, string filter) =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, filter, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Treffer am Namensanfang zuerst: "steu" listet "Steuern" vor "Kfz-Steuer".</summary>
    private static bool StartsWith(string text, string filter) =>
        CultureInfo.CurrentCulture.CompareInfo.IsPrefix(text, filter, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                List.SelectedIndex = Math.Min(List.SelectedIndex + 1, _visible.Count - 1);
                break;
            case Key.Up:
                List.SelectedIndex = Math.Max(List.SelectedIndex - 1, 0);
                break;
            case Key.Enter:
                CommitHighlighted();
                break;
            case Key.Escape:
                Close();
                break;
            default:
                return;
        }
        if (List.SelectedItem is { } item)
        {
            List.ScrollIntoView(item);
        }
        e.Handled = true;
    }

    private async void OnListClick(object sender, MouseButtonEventArgs e)
    {
        if (FindItem(e.OriginalSource as DependencyObject) is not { DataContext: CategoryPickerItem item })
        {
            return;
        }
        if (IsAddChildButton(e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
            await CreateAsync(new CategoryCreateSuggestion("", item.Option));
            return;
        }
        Commit(item.Option);
    }

    private static bool IsAddChildButton(DependencyObject? node)
    {
        while (node is not null and not ListBoxItem)
        {
            if (node is FrameworkElement { Tag: AddChildTag })
            {
                return true;
            }
            node = ParentOf(node);
        }
        return false;
    }

    private const string AddChildTag = "AddChild";

    private void CommitHighlighted()
    {
        if (List.SelectedItem is CategoryPickerItem item)
        {
            Commit(item.Option);
        }
    }

    private void Commit(CategoryOption option)
    {
        SelectedItem = option;
        Close();
    }

    private void Close()
    {
        Toggle.IsChecked = false;
        Toggle.Focus();
    }

    /// <summary>Legt eine Kategorie an; Name und Elternkategorie sind nur Vorschläge, der Dialog lässt beide ändern.</summary>
    private async Task CreateAsync(CategoryCreateSuggestion suggestion)
    {
        Close();
        if (CreateHandler is null || await CreateHandler(suggestion.Name, suggestion.Parent) is not { } created)
        {
            return;
        }
        Insert(created);
        SelectedItem = created;
    }

    /// <summary>Fügt die neue Kategorie hinter dem Teilbaum ihrer Elternkategorie in die Auswahlliste ein.</summary>
    private void Insert(CategoryOption created)
    {
        if (ItemsSource is not IList { IsReadOnly: false, IsFixedSize: false } list)
        {
            return;
        }
        var options = list.OfType<CategoryOption>().ToList();
        var parentPath = created.Path.Contains(CategoryHierarchy.PathSeparator)
            ? created.Path[..created.Path.LastIndexOf(CategoryHierarchy.PathSeparator, StringComparison.Ordinal)]
            : null;
        var parentIndex = parentPath is null ? -1 : options.FindIndex(o => o.Path == parentPath);
        if (parentIndex < 0)
        {
            list.Add(created);
            return;
        }
        var end = parentIndex + 1;
        while (end < options.Count && options[end].Depth > options[parentIndex].Depth)
        {
            end++;
        }
        list.Insert(list.IndexOf(options[end - 1]) + 1, created);
    }

    /// <summary>Setzt den Tastaturfokus auf das Auswahlfeld (z. B. als erstes Feld eines Dialogs).</summary>
    public void FocusSelection() => Toggle.Focus();

    /// <summary>
    /// Der Tooltip des Auswahlfelds verdeckt den des Steuerelements. Deshalb übernimmt er den Hinweis des Aufrufers
    /// (z. B. im Kassenbon) und zeigt nur ohne ihn den allgemeinen.
    /// </summary>
    private void UseCallerToolTip() =>
        Toggle.SetBinding(ToolTipProperty, new Binding(nameof(ToolTip)) { Source = this, TargetNullValue = DefaultHint });

    private void UpdateSelectedText()
    {
        if (SelectedText is null)
        {
            return;
        }
        SelectedText.Text = SelectedItem?.Path ?? (string.IsNullOrEmpty(PlaceholderText) ? "Kategorie wählen" : PlaceholderText);
        SelectedText.SetResourceReference(TextBlock.ForegroundProperty,
            SelectedItem is null ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
    }

    private static ListBoxItem? FindItem(DependencyObject? node)
    {
        while (node is not null and not ListBoxItem)
        {
            node = ParentOf(node);
        }
        return node as ListBoxItem;
    }

    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
}
