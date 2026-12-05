using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Budgeting;

public class Budget : Entity
{
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public decimal MonthlyAmount { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }

    public bool IsActiveIn(DateOnly month) =>
        ValidFrom <= month.LastOfMonth() && (ValidTo is null || ValidTo >= month.FirstOfMonth());

    public void Validate()
    {
        if (MonthlyAmount <= 0)
        {
            throw new DomainException("Bitte einen monatlichen Betrag größer 0 angeben.");
        }
        if (ValidTo is { } to && to < ValidFrom)
        {
            throw new DomainException("Das Ende darf nicht vor dem Beginn liegen.");
        }
    }
}

/// <summary>Dauerauftrag, Abo oder sonstige regelmäßige Buchung.</summary>
public class RecurringTransaction : Entity
{
    public int AccountId { get; set; }
    public string Name { get; set; } = "";
    public string? CounterpartyPattern { get; set; }
    public decimal ExpectedAmount { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public RecurrenceInterval Interval { get; set; }
    public DateOnly NextDueDate { get; set; }
    public bool IsActive { get; set; } = true;
}
