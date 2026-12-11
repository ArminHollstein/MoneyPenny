using System.Windows;
using System.Windows.Controls;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Kategorie zweizeilig: die Endkategorie, darunter klein die übergeordneten. Hauptkategorien und andere Texte ohne Pfad
/// („Aufgeteilt (2)“, „Alle Kategorien“) bleiben einzeilig.
/// </summary>
public sealed class CategoryLabel : StackPanel
{
    private const double DefaultNameFontSize = 14;
    private const double NameLineHeight = 18;
    private const double ParentsLineHeight = 14;

    public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
        nameof(Path), typeof(string), typeof(CategoryLabel), new PropertyMetadata(null, OnAppearanceChanged));

    public static readonly DependencyProperty NameFontSizeProperty = DependencyProperty.Register(
        nameof(NameFontSize), typeof(double), typeof(CategoryLabel), new PropertyMetadata(DefaultNameFontSize, OnAppearanceChanged));

    public static readonly DependencyProperty NameFontWeightProperty = DependencyProperty.Register(
        nameof(NameFontWeight), typeof(FontWeight), typeof(CategoryLabel), new PropertyMetadata(FontWeights.Normal, OnAppearanceChanged));

    public static readonly DependencyProperty IsPlaceholderProperty = DependencyProperty.Register(
        nameof(IsPlaceholder), typeof(bool), typeof(CategoryLabel), new PropertyMetadata(false, OnAppearanceChanged));

    private readonly TextBlock _name = CreateLine(NameLineHeight);
    private readonly TextBlock _parents = CreateLine(ParentsLineHeight);

    public CategoryLabel()
    {
        _parents.SetResourceReference(StyleProperty, "CategoryParents");
        Children.Add(_name);
        Children.Add(_parents);
        Update();
    }

    public string? Path
    {
        get => (string?)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public double NameFontSize
    {
        get => (double)GetValue(NameFontSizeProperty);
        set => SetValue(NameFontSizeProperty, value);
    }

    public FontWeight NameFontWeight
    {
        get => (FontWeight)GetValue(NameFontWeightProperty);
        set => SetValue(NameFontWeightProperty, value);
    }

    /// <summary>Noch nichts gewählt: der Text erscheint gedämpft.</summary>
    public bool IsPlaceholder
    {
        get => (bool)GetValue(IsPlaceholderProperty);
        set => SetValue(IsPlaceholderProperty, value);
    }

    private static TextBlock CreateLine(double lineHeight) => new()
    {
        LineHeight = lineHeight,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static void OnAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((CategoryLabel)d).Update();

    private void Update()
    {
        var (parents, name) = CategoryHierarchy.SplitPath(Path ?? "");
        _name.Text = name;
        _name.FontSize = NameFontSize;
        _name.FontWeight = NameFontWeight;
        _name.SetResourceReference(TextBlock.ForegroundProperty, IsPlaceholder ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        _parents.Text = parents ?? "";
        _parents.Visibility = parents is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
