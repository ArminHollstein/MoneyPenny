using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

/// <summary>
/// Ein Teilbetrag (Split) einer regulären Buchung – die gemeinsame Grundlage aller Auswertungen. Vormerkungen zählen
/// in Auswertungen mit; <see cref="IsPending"/> erlaubt, sie zu kennzeichnen oder für Erkennungen auszulassen.
/// </summary>
public readonly record struct ReportEntry(int TransactionId, int AccountId, DateOnly Date, decimal Amount, int? CategoryId, string Counterparty,
    bool IsPending = false);

/// <summary>
/// Ordnet Teilbeträge über ihre Kategorie Einnahmen oder Ausgaben zu – nach denselben Regeln wie
/// <see cref="CashflowCalculator"/> – und kennt die Kategorie-Hierarchie für Zusammenfassungen.
/// </summary>
public sealed class CategoryClassifier(CategoryHierarchy hierarchy)
{
    public CategoryHierarchy Hierarchy => hierarchy;

    public CategoryDirection DirectionOf(ReportEntry entry) => DirectionOf(entry.CategoryId, entry.Amount);

    /// <summary>Ohne Kategorie entscheidet das Vorzeichen des Betrags.</summary>
    public CategoryDirection DirectionOf(int? categoryId, decimal amount) =>
        Find(categoryId)?.Direction ?? (amount >= 0 ? CategoryDirection.Income : CategoryDirection.Expense);

    /// <summary>Betrag aus Sicht seiner Richtung: Ausgaben positiv, Erstattungen in Ausgabenkategorien negativ.</summary>
    public decimal ValueOf(ReportEntry entry) =>
        DirectionOf(entry) == CategoryDirection.Expense ? -entry.Amount : entry.Amount;

    /// <summary>Fixkosten werden von der Elternkategorie geerbt (z. B. „Wohnen“ → „Miete“).</summary>
    public bool IsFixedCost(int? categoryId) =>
        categoryId is { } id && hierarchy.AncestorsAndSelf(id).Any(c => c.IsFixedCost);

    /// <summary>Fixkosten oder variable Kosten; <c>null</c> für Einnahmen. Ausgaben ohne Kategorie sind variabel.</summary>
    public CostKind? CostKindOf(ReportEntry entry) => CostKindOf(entry.CategoryId, entry.Amount);

    public CostKind? CostKindOf(int? categoryId, decimal amount) =>
        DirectionOf(categoryId, amount) != CategoryDirection.Expense ? null
        : IsFixedCost(categoryId) ? CostKind.Fixed
        : CostKind.Variable;

    /// <summary>„Steuerrelevant“ wird wie Fixkosten von der Elternkategorie geerbt.</summary>
    public bool IsTaxRelevant(int? categoryId) =>
        categoryId is { } id && hierarchy.AncestorsAndSelf(id).Any(c => c.IsTaxRelevant);

    public CashflowItem ToCashflowItem(ReportEntry entry) => new(entry.Amount, Find(entry.CategoryId)?.Direction);

    private Category? Find(int? categoryId) => categoryId is { } id ? hierarchy.Find(id) : null;
}
