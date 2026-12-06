using System.Windows;
using System.Windows.Controls;
using MoneyPenny.Application.Transactions.Search;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Autovervollständigung der Suchsyntax an einer TextBox: <c>controls:SearchAutoComplete.IsEnabled="True"</c> schaltet sie
/// ein, <c>Data</c> liefert die Werte nach einer Kennung (Kategorien, Tags …). Die Logik steckt in
/// <see cref="SearchCompletion"/>, Popup und Tastatur in <see cref="SearchCompletionSession"/>.
/// </summary>
public static class SearchAutoComplete
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(SearchAutoComplete), new PropertyMetadata(false, OnIsEnabledChanged));

    public static readonly DependencyProperty DataProperty = DependencyProperty.RegisterAttached(
        "Data", typeof(ISearchCompletionData), typeof(SearchAutoComplete), new PropertyMetadata(null));

    private static readonly DependencyProperty SessionProperty = DependencyProperty.RegisterAttached(
        "Session", typeof(SearchCompletionSession), typeof(SearchAutoComplete), new PropertyMetadata(null));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    public static ISearchCompletionData? GetData(DependencyObject element) => (ISearchCompletionData?)element.GetValue(DataProperty);

    public static void SetData(DependencyObject element, ISearchCompletionData? value) => element.SetValue(DataProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
        {
            return;
        }
        if ((bool)e.NewValue)
        {
            box.SetValue(SessionProperty, new SearchCompletionSession(box, () => GetData(box)));
        }
        else if (box.GetValue(SessionProperty) is SearchCompletionSession session)
        {
            session.Detach();
            box.ClearValue(SessionProperty);
        }
    }
}
