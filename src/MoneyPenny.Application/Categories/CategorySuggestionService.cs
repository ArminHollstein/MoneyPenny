using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Categories;

/// <summary>Kategorie-Vorschläge aus dem eigenen Verlauf; lädt die Lernbasis je Aufruf einmal.</summary>
public sealed class CategorySuggestionService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<CategorizedBooking>> GetLearningBaseAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Transactions.GetCategorizedBookingsAsync(ct);
    }

    /// <summary>
    /// Suggester über den ganzen Verlauf. Die Lernbasis wird einmal geladen; für viele Buchungen (Liste, Import) den
    /// Suggester wiederverwenden statt <see cref="SuggestForTransactionAsync"/> je Buchung aufzurufen.
    /// </summary>
    public async Task<CategorySuggester> CreateSuggesterAsync(CategorySuggesterOptions? options = null, CancellationToken ct = default) =>
        CategorySuggester.FromHistory(await GetLearningBaseAsync(ct), options);

    /// <summary>
    /// Vorschlag für eine vorhandene Buchung; <c>null</c>, wenn es sie nicht gibt, sie schon kategorisiert, aufgeteilt oder
    /// keine reguläre Buchung ist oder der Verlauf keine verlässliche Aussage hergibt.
    /// </summary>
    public async Task<CategorySuggestion?> SuggestForTransactionAsync(int transactionId, CancellationToken ct = default)
    {
        Transaction? transaction;
        await using (var uow = uowFactory.Create())
        {
            transaction = await uow.Transactions.FindAsync(transactionId, ct);
        }
        // Suggest(Transaction) schließt Umbuchungen, Aufteilungen und kategorisierte Buchungen selbst aus.
        return transaction is null ? null : (await CreateSuggesterAsync(ct: ct)).Suggest(transaction);
    }

    /// <summary>Vorschlag aus den rohen Feldern einer noch nicht gespeicherten Buchung (z. B. im Dialog „Neue Buchung“).</summary>
    public async Task<CategorySuggestion?> SuggestAsync(BookingFacts booking, CancellationToken ct = default) =>
        (await CreateSuggesterAsync(ct: ct)).Suggest(booking);

    /// <summary>Rückblick-Test über alle kategorisierten Buchungen (<see cref="CategorySuggestionEvaluator"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Eine Schwelle oder die Halbwertszeit ist ungültig.</exception>
    public async Task<SuggestionEvaluation> EvaluateAsync(IEnumerable<SuggestionThreshold>? thresholds = null, TimeSpan? halfLife = null,
        CancellationToken ct = default)
    {
        var learningBase = await GetLearningBaseAsync(ct);
        // Rechenlast ohne Datenbank: nicht auf dem aufrufenden (UI-)Thread.
        return await Task.Run(() => CategorySuggestionEvaluator.Evaluate(learningBase, thresholds, halfLife), ct);
    }
}
