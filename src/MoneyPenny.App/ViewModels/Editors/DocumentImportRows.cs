using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Ein eingelesener Beleg mit Art und Hinweisen.</summary>
public sealed record DocumentRow(DocumentSummary Summary)
{
    public string FileName => Summary.FileName;
    public string Title => Summary.Date is { } date && !Summary.Title.Contains($"{date:dd.MM.yyyy}")
        ? $"{Summary.Title} · {date:dd.MM.yyyy}"
        : Summary.Title;
    public bool IsRecognized => Summary.Kind != SecurityDocumentKind.Unknown;
    public string? WarningsText => Summary.Warnings.Count == 0 ? null : string.Join(Environment.NewLine, Summary.Warnings);
}

/// <summary>Transaktion aus einem Beleg; übernehmen lässt sich nur, was noch nicht im Depot steht.</summary>
public sealed partial class DocumentTransactionRow(TransactionPreview preview, Action selectionChanged) : ObservableObject
{
    public TransactionPreview Preview { get; } = preview;
    public bool CanImport => Preview.CanImport;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = preview.CanImport;

    public string TypeText => DisplayNames.Of(Preview.Data.Type) + (Preview.Data.IsSavingsPlan ? " (Sparplan)" : "");
    public string DateText => Preview.Data.Date.ToString("dd.MM.yyyy");
    public string SecurityName => Preview.Data.Security.Name;

    public string SecurityDetail => Preview.NewSecurity is { } guess
        ? $"{Preview.Data.Security.Isin} · neu, wird als {DisplayNames.Of(guess.Type)} ({DisplayNames.Of(guess.AssetClass)}) angelegt"
        : Preview.Data.Security.Isin;

    public string DetailText => Preview.Data.Type switch
    {
        SecurityTransactionType.Dividend => $"brutto {MoneyFormat.Format(Preview.Data.Amount)}, Steuern {MoneyFormat.Format(Preview.Data.Taxes)}",
        SecurityTransactionType.AdvanceLumpSum => $"Vorabpauschale {MoneyFormat.Format(Preview.Data.Amount)}, Steuern {MoneyFormat.Format(Preview.Data.Taxes)}",
        SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut => $"{Quantity(Preview.Data.Quantity)} Stk.",
        _ => $"{Quantity(Preview.Data.Quantity)} Stk. à {MoneyFormat.Format(Preview.Data.Price)}"
             + (Preview.Data.Fees != 0 ? $", Gebühren {MoneyFormat.Format(Preview.Data.Fees)}" : "")
             + (Preview.Data.Taxes != 0 ? $", Steuern {MoneyFormat.Format(Preview.Data.Taxes)}" : ""),
    };

    public decimal? CashAmount => Preview.CashAmount;

    public string BookingText => Preview.Status == DocumentEntryStatus.Duplicate
        ? "Schon im Depot erfasst"
        : Preview.CashMatch is { } match
            ? $"Verknüpft mit Bankbuchung vom {match.BookingDate:dd.MM.yyyy}"
            : Preview.CashAmount is null ? "Keine Buchung auf dem Konto" : "Neue Buchung auf dem Verrechnungskonto";

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && !CanImport)
        {
            IsSelected = false;
            return;
        }
        selectionChanged();
    }

    private static string Quantity(decimal value) => value.ToString("#,##0.#####", MoneyFormat.Culture);
}

/// <summary>Position laut Depotauszug gegenüber dem Bestand in MoneyPenny.</summary>
public sealed record HoldingRow(HoldingPreview Preview)
{
    public string Name => Preview.Data.Security.Name;
    public string Isin => Preview.Data.Security.Isin;
    public string DateText => Preview.Date.ToString("dd.MM.yyyy");
    public string StatementQuantity => Quantity(Preview.Data.Quantity);
    public string BookedQuantity => Preview.SecurityId is null ? "–" : Quantity(Preview.BookedQuantity);
    public string PriceText => Preview.Data.Price is { } price ? MoneyFormat.Format(price) : "–";
    public bool Matches => Preview.SecurityId is not null && Preview.Matches;

    public string StatusText => Preview.SecurityId is null
        ? "Wertpapier nicht in MoneyPenny"
        : Preview.Matches ? "Bestand stimmt" : $"Abweichung {Quantity(Preview.Difference)} Stk.";

    private static string Quantity(decimal value) => value.ToString("#,##0.#####", MoneyFormat.Culture);
}
