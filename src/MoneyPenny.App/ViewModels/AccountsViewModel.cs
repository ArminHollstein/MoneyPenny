using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.ViewModels;

public sealed class AccountCardViewModel(AccountSummary summary)
{
    public int Id => summary.Account.Id;
    public string Name => summary.Account.Name;
    public string Subtitle => string.Join(" · ", new[] { summary.Account.Bank?.Name, DisplayNames.Of(summary.Account.Type) }.Where(s => s is not null));
    public string? Iban => summary.Account.Iban is { } iban ? Domain.Banking.Iban.Format(iban) : null;
    public decimal Balance => summary.Balance;
    public bool HasPending => summary.PendingAmount != 0;

    public string? PendingText => HasPending
        ? $"davon vorgemerkt {MoneyFormat.Format(summary.PendingAmount, signed: true)}"
        : null;
    public string Color => summary.Account.Color ?? "#5B8DEF";
    public SymbolRegular Icon => DisplayNames.IconOf(summary.Account.Type);
    public bool IsArchived => summary.Account.IsArchived;
    public AccountType Type => summary.Account.Type;

    /// <summary>Vertrag der Altersvorsorge: Stand laut Standmitteilung statt Saldenabgleich.</summary>
    public bool IsPension => summary.Account.Type.IsPension();

    public string? Detail => IsPension ? PensionDetail : InterestDetail;

    private string? PensionDetail => string.Join(" · ", new[]
    {
        summary.Account.ContractNumber is { } number ? $"Vertrag {number}" : null,
        summary.Account.MaturityDate is { } start ? $"Rentenbeginn {start:dd.MM.yyyy}" : null,
    }.Where(s => s is not null)) is { Length: > 0 } text ? text : null;

    private string? InterestDetail => summary.Account switch
    {
        { InterestRate: { } rate, MaturityDate: { } maturity } => $"{rate.ToString("0.##", MoneyFormat.Culture)} % · fällig {maturity:dd.MM.yyyy}",
        { InterestRate: { } rate } => $"{rate.ToString("0.##", MoneyFormat.Culture)} % Zinsen",
        { MaturityDate: { } maturity } => $"fällig {maturity:dd.MM.yyyy}",
        _ => null,
    };

    /// <summary>Stand des letzten Imports – zeigt, ab welchem Datum der nächste Export der Bank nötig ist.</summary>
    public string? ImportedUntilText => summary.ImportedUntil is { } date ? $"Buchungen bis {date:dd.MM.yyyy}" : null;

    public bool HasReconciliation => summary.LastReconciliation is not null;
    public bool IsReconciled => summary.LastReconciliation?.IsBalanced == true;

    public string? ReconciliationText => summary.LastReconciliation switch
    {
        null => null,
        { } r when IsPension => $"Standmitteilung vom {r.Date:dd.MM.yyyy}",
        { IsBalanced: true } r => $"Abgeglichen am {r.Date:dd.MM.yyyy}",
        { } r => $"Differenz {MoneyFormat.Format(r.Difference, signed: true)} zum Auszug vom {r.Date:dd.MM.yyyy}",
    };
}

public sealed record AccountGroup(string Title, decimal Total, IReadOnlyList<AccountCardViewModel> Accounts);

public sealed partial class AccountsViewModel(
    AccountService accounts,
    EditorLauncher editors,
    AppNavigator navigator,
    DialogService dialogs) : PageViewModel(dialogs)
{
    public ObservableCollection<AccountGroup> Groups { get; } = [];

    [ObservableProperty]
    public partial bool ShowArchived { get; set; }

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial decimal TotalAssets { get; set; }

    [ObservableProperty]
    public partial decimal TotalLiabilities { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    private IReadOnlyList<AccountSummary> _summaries = [];

    partial void OnShowArchivedChanged(bool value) => _ = RunAsync(LoadAsync);

    partial void OnSearchTextChanged(string? value) => BuildGroups();

    protected override async Task LoadAsync()
    {
        _summaries = await accounts.GetSummariesAsync(ShowArchived);
        var active = _summaries.Where(s => !s.Account.IsArchived).ToList();
        TotalAssets = active.Where(s => !s.Account.IsLiability).Sum(s => s.Balance);
        TotalLiabilities = -active.Where(s => s.Account.IsLiability).Sum(s => s.Balance);
        BuildGroups();
    }

    [RelayCommand]
    private async Task NewAccountAsync()
    {
        if (await editors.EditAccountAsync(null))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditAsync(AccountCardViewModel card)
    {
        if (await editors.EditAccountAsync(card.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private void ShowTransactions(AccountCardViewModel card) => navigator.ShowTransactions(card.Id);

    [RelayCommand]
    private async Task NewTransactionAsync(AccountCardViewModel card)
    {
        if (await editors.NewTransactionAsync(card.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task ReconcileAsync(AccountCardViewModel card)
    {
        if (card.IsPension)
        {
            await RecordPensionStatementAsync(card);
            return;
        }
        var result = await editors.ReconcileAsync(card.Id, card.Name, card.Balance);
        if (result is not { } r)
        {
            return;
        }
        if (r.IsBalanced)
        {
            Dialogs.ShowSuccess($"„{card.Name}“ stimmt mit dem Kontoauszug überein.");
        }
        else
        {
            Dialogs.ShowWarning("Differenz gefunden",
                $"Berechnet {MoneyFormat.Format(r.CalculatedBalance)}, laut Auszug {MoneyFormat.Format(r.StatementBalance)} – Differenz {MoneyFormat.Format(r.Difference, signed: true)}.");
        }
        await RunAsync(LoadAsync);
    }

    private async Task RecordPensionStatementAsync(AccountCardViewModel card)
    {
        var valuation = await editors.RecordPensionStatementAsync(card.Id, card.Name, card.Balance);
        if (valuation is { } v)
        {
            var show = new MessageAction("Anzeigen", () =>
            {
                navigator.ShowTransactions(card.Id);
                return Task.CompletedTask;
            });
            Dialogs.ShowSuccess(v == 0
                ? $"Stand von „{card.Name}“ erfasst – keine Wertentwicklung seit der letzten Mitteilung."
                : $"Stand von „{card.Name}“ erfasst – Wertentwicklung {MoneyFormat.Format(v, signed: true)}.", show);
        }
        // Auch nach Abbruch neu laden: Im Dialog gelöschte Mitteilungen ändern den Stand sofort.
        await RunAsync(LoadAsync);
    }

    [RelayCommand]
    private async Task ToggleArchiveAsync(AccountCardViewModel card)
    {
        if (!card.IsArchived && card.Balance != 0
            && !await Dialogs.ConfirmAsync("Konto archivieren",
                $"„{card.Name}“ hat noch einen Saldo von {MoneyFormat.Format(card.Balance)}. Trotzdem archivieren? Der Saldo zählt weiter zum Vermögen.",
                "A_rchivieren"))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await accounts.SetArchivedAsync(card.Id, !card.IsArchived);
            await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteAsync(AccountCardViewModel card)
    {
        if (!await Dialogs.ConfirmAsync("Konto löschen", $"„{card.Name}“ endgültig löschen?", "_Löschen", destructive: true))
        {
            return;
        }
        await RunAsync(async () =>
        {
            await accounts.DeleteAsync(card.Id);
            Dialogs.ShowSuccess($"„{card.Name}“ wurde gelöscht.");
            await LoadAsync();
        });
    }

    private void BuildGroups()
    {
        var term = SearchText?.Trim();
        var cards = _summaries.Select(s => new AccountCardViewModel(s))
            .Where(c => string.IsNullOrEmpty(term)
                        || c.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                        || c.Subtitle.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                        || (c.Iban?.Replace(" ", "").Contains(term.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) ?? false));

        Groups.Clear();
        foreach (var group in cards.GroupBy(c => c.Type).OrderBy(g => g.Key))
        {
            Groups.Add(new AccountGroup(DisplayNames.PluralOf(group.Key), group.Sum(c => c.Balance), group.ToList()));
        }
        IsEmpty = _summaries.Count == 0;
    }
}
