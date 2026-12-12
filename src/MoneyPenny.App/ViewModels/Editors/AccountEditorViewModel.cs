using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class AccountEditorViewModel(AccountService accounts, BankService banks) : EditorViewModel
{
    private int? _id;

    public override string Title => _id is null ? "Neues Konto" : "Konto bearbeiten";

    public IReadOnlyList<Option<AccountType>> Types { get; } =
        Enum.GetValues<AccountType>().Select(t => new Option<AccountType>(t, DisplayNames.Of(t))).ToList();

    public IReadOnlyList<string> Colors => ColorPalette.Colors;

    public List<Option<int?>> Banks { get; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInterest), nameof(ShowMaturity), nameof(OpeningBalanceHint), nameof(IsPension),
        nameof(ShowIban), nameof(BankLabel), nameof(MaturityLabel), nameof(OpeningDateLabel))]
    public partial Option<AccountType> SelectedType { get; set; } = null!;

    [ObservableProperty]
    public partial Option<int?>? SelectedBank { get; set; }

    [ObservableProperty]
    public partial string? Iban { get; set; }

    [ObservableProperty]
    public partial string? ContractNumber { get; set; }

    [ObservableProperty]
    public partial string Currency { get; set; } = "EUR";

    [ObservableProperty]
    public partial string OpeningBalanceText { get; set; } = "0,00";

    [ObservableProperty]
    public partial DateTime? OpeningDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? InterestRateText { get; set; }

    [ObservableProperty]
    public partial DateTime? MaturityDate { get; set; }

    [ObservableProperty]
    public partial string? SelectedColor { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    public bool ShowInterest => SelectedType.Value.HasInterest();
    public bool ShowMaturity => SelectedType.Value.HasMaturity();

    /// <summary>Altersvorsorge: Vertragsnummer statt IBAN, Anbieter statt Bank, Rentenbeginn statt Fälligkeit.</summary>
    public bool IsPension => SelectedType.Value.IsPension();
    public bool ShowIban => !IsPension;
    public string BankLabel => IsPension ? "Anbieter (optional)" : "Bank";
    public string MaturityLabel => IsPension ? "Rentenbeginn / Ablauf" : "Fällig am";
    public string OpeningDateLabel => IsPension ? "Vertragsbeginn" : "Anfangsdatum";

    public string OpeningBalanceHint => SelectedType.Value switch
    {
        var t when t.IsLiability() => "Offene Restschuld als negativen Betrag eintragen, z. B. -15.000,00.",
        var t when t.IsPension() => "Wert laut Standmitteilung zum Vertragsbeginn bzw. Anfangsdatum. Spätere Stände über „Stand erfassen“ auf der Kontokarte.",
        _ => "Kontostand zu Beginn des Anfangsdatums laut Kontoauszug.",
    };

    /// <summary>Ein neuer Vorsorgevertrag läuft meist über eine Versicherung, nicht über eine der Banken.</summary>
    partial void OnSelectedTypeChanged(Option<AccountType> oldValue, Option<AccountType> newValue)
    {
        if (_id is null && oldValue is not null && newValue.Value.IsPension() && !oldValue.Value.IsPension() && Banks.Count > 0)
        {
            SelectedBank = Banks[0];
        }
    }

    public async Task InitializeAsync(int? accountId)
    {
        _id = accountId;
        Banks.Add(new Option<int?>(null, "Keine Bank"));
        Banks.AddRange((await banks.GetAllAsync()).Select(b => new Option<int?>(b.Id, b.Name)));
        SelectedType = Types[0];
        SelectedBank = Banks.Skip(1).FirstOrDefault() ?? Banks[0];
        SelectedColor = Colors[0];

        if (accountId is { } id && await accounts.GetAsync(id) is { } account)
        {
            Name = account.Name;
            SelectedType = Types.First(t => t.Value == account.Type);
            SelectedBank = Banks.First(b => b.Value == account.BankId);
            Iban = Domain.Banking.Iban.Format(account.Iban);
            ContractNumber = account.ContractNumber;
            Currency = account.Currency;
            OpeningBalanceText = AmountParser.Format(account.OpeningBalance);
            OpeningDate = account.OpeningDate.ToDateTime();
            InterestRateText = account.InterestRate is { } rate ? AmountParser.Format(rate) : null;
            MaturityDate = account.MaturityDate.ToDateTime();
            SelectedColor = account.Color ?? Colors[0];
            Notes = account.Notes;
        }
        OnPropertyChanged(nameof(Title));
    }

    protected override async Task SaveCoreAsync()
    {
        if (!AmountParser.TryParse(OpeningBalanceText, out var opening))
        {
            throw new DomainException("Der Anfangssaldo ist keine gültige Zahl.");
        }
        decimal? interest = null;
        if (ShowInterest && !string.IsNullOrWhiteSpace(InterestRateText))
        {
            interest = AmountParser.ParseOrNull(InterestRateText) ?? throw new DomainException("Der Zinssatz ist keine gültige Zahl.");
        }

        await accounts.SaveAsync(new AccountDraft(
            _id, Name, SelectedBank?.Value, SelectedType.Value, IsPension ? null : Iban, Currency, opening,
            OpeningDate.ToDateOnly() ?? throw new DomainException("Bitte ein Anfangsdatum angeben."),
            interest, ShowMaturity ? MaturityDate.ToDateOnly() : null, SelectedColor, Notes,
            IsPension ? ContractNumber : null));
    }
}
