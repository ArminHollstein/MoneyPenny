using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Banking;

public class Account : Entity
{
    public string Name { get; set; } = "";
    public int? BankId { get; set; }
    public Bank? Bank { get; set; }
    public AccountType Type { get; set; }
    public string? Iban { get; set; }
    public string Currency { get; set; } = "EUR";

    /// <summary>Kontostand zu Beginn von <see cref="OpeningDate"/>; Buchungen davor zählen nicht zum Saldo.</summary>
    public decimal OpeningBalance { get; set; }
    public DateOnly OpeningDate { get; set; }

    public bool IsArchived { get; set; }
    public int SortOrder { get; set; }
    public decimal? InterestRate { get; set; }
    public DateOnly? MaturityDate { get; set; }
    public string? Color { get; set; }
    public string? Notes { get; set; }

    /// <summary>Vertragsnummer eines Vorsorgevertrags; steht sie im Verwendungszweck, ist die Buchung ein Beitrag dazu.</summary>
    public string? ContractNumber { get; set; }

    public bool IsLiability => Type.IsLiability();

    /// <summary>Buchungen vor dem Anfangsdatum gelten als im Anfangssaldo enthalten und zählen nicht zum Kontostand.</summary>
    public bool IsBeforeOpening(DateOnly date) => date < OpeningDate;

    /// <summary>
    /// Zieht das Anfangsdatum auf <paramref name="newDate"/> vor, damit Buchungen ab dann zum Kontostand zählen.
    /// <paramref name="includedBookingsInGap"/> ist die Summe der übrigen Buchungen zwischen neuem und bisherigem Anfangsdatum:
    /// Sie stecken schon im Anfangssaldo und werden herausgerechnet, damit sich der Stand nur um die gewünschten Buchungen ändert.
    /// </summary>
    public void MoveOpeningDate(DateOnly newDate, decimal includedBookingsInGap)
    {
        if (!IsBeforeOpening(newDate))
        {
            throw new DomainException("Das neue Anfangsdatum muss vor dem bisherigen liegen.");
        }
        OpeningBalance -= includedBookingsInGap;
        OpeningDate = newDate;
    }
}
