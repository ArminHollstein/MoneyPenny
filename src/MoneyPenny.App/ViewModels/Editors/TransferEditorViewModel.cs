using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class TransferEditorViewModel(TransactionService transactions, LookupService lookup) : EditorViewModel
{
    private int? _transactionId;

    public override string Title => _transactionId is null ? "Neue Umbuchung" : "Umbuchung bearbeiten";
    public override double DialogWidth => 520;

    public ObservableCollection<AccountOption> Accounts { get; } = [];

    /// <summary>Ab- und Zugangsbuchung nach dem Speichern.</summary>
    public IReadOnlyList<int> SavedTransactionIds { get; private set; } = [];

    [ObservableProperty]
    public partial AccountOption? FromAccount { get; set; }

    [ObservableProperty]
    public partial AccountOption? ToAccount { get; set; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string Purpose { get; set; } = "";

    public async Task InitializeAsync(TransferDraft? existing, int? defaultFromAccountId)
    {
        _transactionId = existing?.TransactionId;
        foreach (var account in await lookup.GetAccountsInUseAsync(existing?.FromAccountId, existing?.ToAccountId))
        {
            Accounts.Add(account);
        }

        if (existing is not null)
        {
            FromAccount = Accounts.FirstOrDefault(a => a.Id == existing.FromAccountId);
            ToAccount = Accounts.FirstOrDefault(a => a.Id == existing.ToAccountId);
            Date = existing.Date.ToDateTime();
            AmountText = AmountParser.Format(existing.Amount);
            Purpose = existing.Purpose;
        }
        else
        {
            FromAccount = Accounts.FirstOrDefault(a => a.Id == defaultFromAccountId) ?? Accounts.FirstOrDefault();
            ToAccount = Accounts.FirstOrDefault(a => a != FromAccount);
        }
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void Swap() => (FromAccount, ToAccount) = (ToAccount, FromAccount);

    protected override async Task SaveCoreAsync()
    {
        if (!AmountParser.TryParse(AmountText, out var amount))
        {
            throw new DomainException("Bitte einen gültigen Betrag eingeben.");
        }
        SavedTransactionIds = await transactions.SaveTransferAsync(new TransferDraft(
            _transactionId,
            FromAccount?.Id ?? throw new DomainException("Bitte ein Quellkonto auswählen."),
            ToAccount?.Id ?? throw new DomainException("Bitte ein Zielkonto auswählen."),
            Date.ToDateOnly() ?? throw new DomainException("Bitte ein Datum angeben."),
            Math.Abs(amount),
            Purpose));
    }
}
