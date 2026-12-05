using System.Globalization;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Investments;

/// <summary>
/// Depot-Transaktionen. Jede Transaktion mit Geldfluss hält automatisch eine passende Buchung auf dem
/// Verrechnungskonto aktuell (anlegen, ändern, löschen) – die Buchung wird nur hier bearbeitet.
/// </summary>
public sealed class SecurityTransactionService(IUnitOfWorkFactory uowFactory)
{
    private const decimal QuantityTolerance = 0.000001m;
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public async Task<IReadOnlyList<SecurityTransaction>> GetAllAsync(int depotId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Investments.GetTransactionsAsync(depotId, ct))
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).ToList();
    }

    public async Task<SecurityTransaction?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.FindTransactionAsync(id, ct);
    }

    /// <summary>Id der Depot-Transaktion zu einer Buchung auf dem Verrechnungskonto, falls vorhanden.</summary>
    public async Task<int?> FindByCashTransactionAsync(int cashTransactionId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Investments.FindByCashTransactionAsync(cashTransactionId, ct))?.Id;
    }

    public async Task<int> SaveAsync(SecurityTransactionDraft draft, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var depot = await uow.Investments.FindDepotAsync(draft.DepotId, ct) ?? throw new DomainException("Bitte ein Depot auswählen.");
        var security = draft.SecurityId is { } securityId ? await uow.Investments.FindSecurityAsync(securityId, ct) : null;

        var transaction = draft.Id is { } id
            ? await uow.Investments.FindTransactionAsync(id, ct) ?? throw new DomainException("Die Transaktion existiert nicht mehr.")
            : new SecurityTransaction();
        Apply(transaction, draft);
        transaction.Validate();

        var others = (await uow.Investments.GetTransactionsAsync(depot.Id, ct)).Where(t => t.Id != draft.Id);
        EnsureNoOverselling([.. others, transaction]);

        if (draft.Id is null)
        {
            uow.Investments.AddTransaction(transaction);
        }
        await SyncCashTransactionAsync(uow, transaction, depot, security, draft.LinkCashTransactionId, ct);
        await uow.SaveChangesAsync(ct);
        return transaction.Id;
    }

    /// <summary>Depot-Transaktion, zu der eine Kontobuchung gehört (z. B. die Abbuchung eines Kaufs); sonst <c>null</c>.</summary>
    public async Task<LinkedDepotTransaction?> FindLinkedByCashTransactionAsync(int cashTransactionId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindByCashTransactionAsync(cashTransactionId, ct) is not { } link
            || await uow.Investments.FindTransactionAsync(link.Id, ct) is not { } transaction)
        {
            return null;
        }
        var depot = await uow.Investments.FindDepotAsync(transaction.DepotId, ct);
        return new LinkedDepotTransaction(transaction.Id, transaction.Type, transaction.Date, transaction.Security?.Name, depot?.Name ?? "?");
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindTransactionAsync(id, ct) is not { } transaction)
        {
            return;
        }
        var remaining = (await uow.Investments.GetTransactionsAsync(transaction.DepotId, ct)).Where(t => t.Id != id).ToList();
        EnsureNoOverselling(remaining);

        if (transaction.CashTransaction is { } cash)
        {
            uow.Transactions.Remove(cash);
        }
        uow.Investments.RemoveTransaction(transaction);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Beschreibung für den Verwendungszweck, z. B. "Kauf 10 Stk. à 98,50 €".</summary>
    public static string Describe(SecurityTransaction t)
    {
        string Money(decimal value) => value.ToString("C", German);
        string Quantity(decimal value) => value.ToString("0.######", German);
        return t.Type switch
        {
            SecurityTransactionType.Buy => $"Kauf {Quantity(t.Quantity)} Stk. à {Money(t.Price)}",
            SecurityTransactionType.Sell => $"Verkauf {Quantity(t.Quantity)} Stk. à {Money(t.Price)}",
            SecurityTransactionType.Dividend => $"Dividende/Ausschüttung {Money(t.Amount)} brutto",
            SecurityTransactionType.Fee => "Gebühr",
            SecurityTransactionType.Tax => t.Amount < 0 ? "Steuererstattung" : "Steuern",
            SecurityTransactionType.AdvanceLumpSum => $"Vorabpauschale {Money(t.Amount)}",
            SecurityTransactionType.Split => $"Split 1:{Quantity(t.SplitRatio ?? 1)}",
            SecurityTransactionType.DeliveryIn => $"Einlieferung {Quantity(t.Quantity)} Stk.",
            SecurityTransactionType.DeliveryOut => $"Auslieferung {Quantity(t.Quantity)} Stk.",
            _ => t.Type.ToString(),
        };
    }

    private static void Apply(SecurityTransaction t, SecurityTransactionDraft d)
    {
        t.DepotId = d.DepotId;
        t.SecurityId = d.SecurityId;
        t.Type = d.Type;
        t.Date = d.Date;
        var tradesShares = d.Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell
            or SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut;
        t.Quantity = tradesShares ? d.Quantity : 0;
        t.Price = tradesShares ? d.Price : 0;
        t.Amount = tradesShares || d.Type == SecurityTransactionType.Split ? 0 : d.Amount;
        t.Fees = d.Type is SecurityTransactionType.Split or SecurityTransactionType.Dividend ? 0 : d.Fees;
        t.Taxes = d.Type is SecurityTransactionType.Split or SecurityTransactionType.Fee or SecurityTransactionType.Tax ? 0 : d.Taxes;
        t.SplitRatio = d.Type == SecurityTransactionType.Split ? d.SplitRatio : null;
        t.ExemptionUsed = d.ExemptionUsed;
        t.Notes = string.IsNullOrWhiteSpace(d.Notes) ? null : d.Notes.Trim();
        t.SavingsPlanId = d.SavingsPlanId;
    }

    /// <summary>Kein Verkauf darf zu irgendeinem Zeitpunkt mehr Stücke abgeben, als im Depot liegen.</summary>
    private static void EnsureNoOverselling(IEnumerable<SecurityTransaction> transactions)
    {
        var held = new Dictionary<int, PositionState>();
        foreach (var t in PortfolioCalculator.Ordered(transactions).Where(t => t.SecurityId is not null))
        {
            var id = t.SecurityId!.Value;
            var state = held.GetValueOrDefault(id) ?? PositionState.Empty(id);
            if (t.Type is SecurityTransactionType.Sell or SecurityTransactionType.DeliveryOut && t.Quantity > state.Quantity + QuantityTolerance)
            {
                throw new DomainException(
                    $"Am {t.Date:dd.MM.yyyy} wären nur {state.Quantity.ToString("0.######", German)} Stück im Bestand – " +
                    $"es können nicht {t.Quantity.ToString("0.######", German)} abgegeben werden.");
            }
            held[id] = PortfolioCalculator.Apply(state, t);
        }
    }

    /// <summary>
    /// Hält die Buchung auf dem Verrechnungskonto passend zur Transaktion. Mit <paramref name="linkCashTransactionId"/>
    /// wird eine vorhandene Buchung (z. B. aus dem Kontoauszug-Import) übernommen statt eine neue anzulegen.
    /// Buchungen aus einem Kontoauszug behalten Datum und Texte der Bank; es ändern sich nur Art und Aufteilung.
    /// </summary>
    private static async Task SyncCashTransactionAsync(IUnitOfWork uow, SecurityTransaction t, Depot depot, Security? security,
        int? linkCashTransactionId, CancellationToken ct)
    {
        if (t.CashAmount is not { } amount)
        {
            if (t.CashTransaction is { } obsolete)
            {
                uow.Transactions.Remove(obsolete);
                t.CashTransaction = null;
                t.CashTransactionId = null;
            }
            return;
        }

        var systemCategories = (await uow.Categories.GetAllAsync(ct))
            .Where(c => c.SystemKey is not null).ToDictionary(c => c.SystemKey!.Value, c => c.Id);
        int? Category(SystemCategoryKey key) => systemCategories.TryGetValue(key, out var id) ? id : null;

        var cash = t.CashTransaction;
        if (cash is null && linkCashTransactionId is { } linkId)
        {
            cash = await FindLinkableAsync(uow, linkId, depot, amount, ct);
            t.CashTransaction = cash;
        }
        if (cash is null)
        {
            cash = Transaction.Create(depot.SettlementAccountId, t.Date, amount, "", "");
            uow.Transactions.Add(cash);
            t.CashTransaction = cash;
        }
        cash.AccountId = depot.SettlementAccountId;
        cash.Kind = t.CashKind;
        if (cash.ImportHash is null)
        {
            cash.BookingDate = t.Date;
            cash.Counterparty = security?.Name ?? $"Depot {depot.Name}";
            cash.Purpose = Describe(t);
        }
        cash.SetAmountAndSplits(amount, t.CashSplits(Category));
    }

    private static async Task<Transaction> FindLinkableAsync(IUnitOfWork uow, int transactionId, Depot depot, decimal amount, CancellationToken ct)
    {
        var cash = await uow.Transactions.FindAsync(transactionId, ct);
        if (cash is null || cash.AccountId != depot.SettlementAccountId || cash.Amount != amount
            || await uow.Investments.FindByCashTransactionAsync(cash.Id, ct) is not null
            || await uow.Transactions.FindTransferByTransactionAsync(cash.Id, ct) is not null)
        {
            throw new DomainException("Die passende Buchung auf dem Verrechnungskonto ist nicht mehr verfügbar – bitte die Vorschau neu laden.");
        }
        return cash;
    }
}
