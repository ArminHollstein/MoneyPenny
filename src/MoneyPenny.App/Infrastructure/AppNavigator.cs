using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.App.ViewModels;
using MoneyPenny.App.ViewModels.Reports;
using MoneyPenny.App.Views.Pages;
using MoneyPenny.Domain.Common;
using Wpf.Ui;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Navigation zwischen Seiten mit Vorbelegung (z. B. Buchungen eines Kontos).</summary>
public sealed class AppNavigator(INavigationService navigation, TransactionsViewModel transactions, IServiceProvider services)
{
    public void ShowTransactions(int? accountId = null, bool onlyUncategorized = false)
    {
        transactions.PrepareFilter(accountId, onlyUncategorized);
        navigation.Navigate(typeof(TransactionsPage));
    }

    /// <summary>Buchungen einer Kategorie im Zeitraum (aus einer Auswertung); <c>null</c> = ohne Kategorie.</summary>
    public void ShowCategoryTransactions(int? categoryId, DateOnly from, DateOnly to, int? accountId = null)
    {
        transactions.PrepareCategoryFilter(categoryId, from, to, accountId);
        navigation.Navigate(typeof(TransactionsPage));
    }

    /// <summary>
    /// Buchungen, die zu einem Suchtext (z. B. <c>kosten:fix</c>) im Zeitraum passen. Der Suchtext steht danach im Suchfeld der
    /// Buchungsseite und lässt sich dort von Hand ändern – der Sprung ist nur eine Abkürzung dorthin.
    /// </summary>
    public void ShowSearchTransactions(string searchText, DateOnly from, DateOnly to, int? accountId = null)
    {
        transactions.PrepareSearchFilter(searchText, from, to, accountId);
        navigation.Navigate(typeof(TransactionsPage));
    }

    /// <summary>Genau diese Buchungen auf der Buchungsseite, z. B. die Zahlungen eines erkannten Abos.</summary>
    public Task ShowTransactionIdsAsync(IReadOnlyCollection<int> ids, string description) => transactions.ShowIdsAsync(ids, description);

    /// <summary>„Anzeigen“ für eine Meldung über bestimmte Buchungen.</summary>
    public MessageAction ShowTransactionsAction(IReadOnlyCollection<int> ids, string description) => transactions.ShowAction(ids, description);

    public void ShowAccounts() => navigation.Navigate(typeof(AccountsPage));

    public void ShowDepots() => navigation.Navigate(typeof(DepotsPage));

    /// <summary>
    /// Auswertungen → Depots mit diesem Depot. Das ViewModel wird erst hier geholt, weil es selbst den Navigator braucht –
    /// im Konstruktor ergäbe das einen Kreis.
    /// </summary>
    public void ShowDepotReport(int depotId)
    {
        services.GetRequiredService<ReportsViewModel>().PrepareDepotReport(depotId);
        navigation.Navigate(typeof(ReportsPage));
    }

    /// <summary>Auswertungen → Abos &amp; Verträge mit diesem Zeitraum, für ein Konto (Name) oder alle Konten (<c>null</c>).</summary>
    public void ShowRecurringReport(DateRange period, string? accountName)
    {
        services.GetRequiredService<ReportsViewModel>().PrepareRecurringReport(period, accountName);
        navigation.Navigate(typeof(ReportsPage));
    }
}
