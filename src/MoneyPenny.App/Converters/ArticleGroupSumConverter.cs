using System.Collections;
using System.Globalization;
using System.Windows.Data;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;

namespace MoneyPenny.App.Converters;

/// <summary>Gruppenkopf der Artikelliste: Summe der Ausgaben aller Artikel der Gruppe („12,34 €“).</summary>
public sealed class ArticleGroupSumConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is IEnumerable items ? MoneyFormat.Format(items.OfType<ArticleRow>().Sum(r => r.Article.Spent)) : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
