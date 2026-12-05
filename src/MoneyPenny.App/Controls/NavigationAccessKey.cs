using System.Windows;
using System.Windows.Controls;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Zugriffstaste für Einträge der Navigation (<c>NavigationViewItem</c>), z. B. <c>NavigationAccessKey.Text="_Konten"</c>.
/// Deren Vorlage erkennt kein „_“ im <c>Content</c>, und der Inhalt muss als reiner Text für die Breadcrumb-Leiste bleiben –
/// deshalb zeigt eine eigene Inhaltsvorlage den Text mit Zugriffstaste an.
/// </summary>
public static class NavigationAccessKey
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(NavigationAccessKey), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ContentControl item && e.NewValue is string text)
        {
            item.ContentTemplate = AccessTextTemplate(text);
        }
    }

    private static DataTemplate AccessTextTemplate(string text)
    {
        var factory = new FrameworkElementFactory(typeof(AccessText));
        factory.SetValue(AccessText.TextProperty, text);
        var template = new DataTemplate { VisualTree = factory };
        template.Seal();
        return template;
    }
}
