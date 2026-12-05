using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Investments;

/// <summary>
/// Vorgang in einem Depot. Je nach <see cref="Type"/> sind andere Felder relevant:
/// Kauf/Verkauf/Ein-/Auslieferung: Stück, Kurs, Gebühren, Steuern; Dividende: Betrag (brutto) und Steuern;
/// Gebühr/Steuer: Betrag; Vorabpauschale: Betrag (Bemessungsgrundlage) und Steuern; Split: Verhältnis.
/// </summary>
public class SecurityTransaction : Entity
{
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }

    /// <summary>Bei Depotgebühren oder Steuern ohne Bezug zu einem Wertpapier leer.</summary>
    public int? SecurityId { get; set; }
    public Security? Security { get; set; }
    public SecurityTransactionType Type { get; set; }
    public DateOnly Date { get; set; }
    public decimal Quantity { get; set; }
    public decimal Price { get; set; }

    /// <summary>Bruttobetrag bei Dividende, Gebühr, Steuer und Vorabpauschale.</summary>
    public decimal Amount { get; set; }
    public decimal Fees { get; set; }
    public decimal Taxes { get; set; }

    /// <summary>Bei Splits: neue Stücke je alter Stück (z. B. 4 bei 4:1).</summary>
    public decimal? SplitRatio { get; set; }

    /// <summary>Zugehörige Buchung auf dem Verrechnungskonto.</summary>
    public int? CashTransactionId { get; set; }
    public Transaction? CashTransaction { get; set; }
    public int? SavingsPlanId { get; set; }

    /// <summary>Laut Abrechnung verbrauchter Freistellungsauftrag.</summary>
    public decimal? ExemptionUsed { get; set; }
    public string? Notes { get; set; }

    public decimal Volume => Quantity * Price;

    /// <summary>Kurswert wie auf der Abrechnung: Stück × Kurs, kaufmännisch auf Cent gerundet.</summary>
    public decimal SettlementVolume => Math.Round(Volume, 2, MidpointRounding.AwayFromZero);

    public bool ChangesQuantity => Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell
        or SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut or SecurityTransactionType.Split;

    public bool RequiresSecurity => Type is not (SecurityTransactionType.Fee or SecurityTransactionType.Tax);

    /// <summary>Betrag auf dem Verrechnungskonto (negativ = Abgang); <c>null</c>, wenn kein Geld fließt.</summary>
    public decimal? CashAmount => Type switch
    {
        SecurityTransactionType.Buy => -(SettlementVolume + Fees + Taxes),
        SecurityTransactionType.Sell => SettlementVolume - Fees - Taxes,
        SecurityTransactionType.Dividend => Amount - Taxes,
        SecurityTransactionType.Fee => -Amount,
        SecurityTransactionType.Tax => -Amount,
        SecurityTransactionType.AdvanceLumpSum => Taxes == 0 ? null : -Taxes,
        _ => null,
    };

    /// <summary>
    /// Aufteilung der Verrechnungsbuchung: Dividenden brutto als Einnahme und Steuern als Ausgabe,
    /// damit Auswertungen beides getrennt zeigen. Kauf/Verkauf sind Vermögenstausch und bleiben unkategorisiert.
    /// </summary>
    public IReadOnlyList<SplitLine> CashSplits(Func<SystemCategoryKey, int?> category)
    {
        var total = CashAmount ?? 0;
        return Type switch
        {
            SecurityTransactionType.Dividend when Taxes != 0 =>
                [new SplitLine(Amount, category(SystemCategoryKey.Dividends)), new SplitLine(-Taxes, category(SystemCategoryKey.CapitalGainsTax), "Steuern")],
            SecurityTransactionType.Dividend => [new SplitLine(total, category(SystemCategoryKey.Dividends))],
            SecurityTransactionType.Fee => [new SplitLine(total, category(SystemCategoryKey.DepotFees))],
            SecurityTransactionType.Tax or SecurityTransactionType.AdvanceLumpSum => [new SplitLine(total, category(SystemCategoryKey.CapitalGainsTax))],
            _ => [new SplitLine(total, null)],
        };
    }

    public TransactionKind CashKind =>
        Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell ? TransactionKind.SecurityTrade : TransactionKind.Regular;

    public void Validate()
    {
        if (RequiresSecurity && SecurityId is null)
        {
            throw new DomainException("Bitte ein Wertpapier auswählen.");
        }
        switch (Type)
        {
            case SecurityTransactionType.Buy or SecurityTransactionType.Sell or SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut:
                if (Quantity <= 0) throw new DomainException("Bitte eine Stückzahl größer 0 angeben.");
                if (Price < 0) throw new DomainException("Der Kurs darf nicht negativ sein.");
                break;
            case SecurityTransactionType.Split:
                if (SplitRatio is not > 0) throw new DomainException("Bitte ein Split-Verhältnis größer 0 angeben (z. B. 4 für 4:1).");
                break;
            case SecurityTransactionType.Dividend or SecurityTransactionType.Fee:
                if (Amount <= 0) throw new DomainException("Bitte einen Betrag größer 0 angeben.");
                break;
            case SecurityTransactionType.Tax:
                if (Amount == 0) throw new DomainException("Bitte einen Steuerbetrag angeben (Erstattungen negativ).");
                break;
        }
        if (Fees < 0) throw new DomainException("Gebühren dürfen nicht negativ sein.");
    }
}
