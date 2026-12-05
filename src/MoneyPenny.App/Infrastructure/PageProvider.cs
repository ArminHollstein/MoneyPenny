using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Abstractions;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Lässt die NavigationView ihre Seiten aus dem DI-Container beziehen.</summary>
public sealed class PageProvider(IServiceProvider services) : INavigationViewPageProvider
{
    public object? GetPage(Type pageType) => services.GetRequiredService(pageType);
}
