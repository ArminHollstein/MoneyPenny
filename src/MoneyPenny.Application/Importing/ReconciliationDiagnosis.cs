using System.Globalization;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Importing;

/// <summary>
/// Mögliche Ursache einer Saldoabweichung nach dem Import. <see cref="Effect"/> ist der Beitrag zur Abweichung
/// (berechnet minus Datei); <see cref="Explains"/> heißt, dieser Posten allein erklärt sie genau.
/// </summary>
public sealed record ReconciliationHint(string Text, decimal Effect, bool Explains);

/// <summary>
/// Sucht nach einem Import mit abweichendem Saldo die üblichen Ursachen: nicht übernommene Zeilen der Datei,
/// Buchungen im Zeitraum der Datei, die nicht aus ihr stammen (von Hand oder per Beleg-Import erfasst),
/// und ein Anfangssaldo, der nicht zum Saldo vor der ersten Zeile der Datei passt.
/// </summary>
public static class ReconciliationDiagnosis
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static IReadOnlyList<ReconciliationHint> Analyze(
        ReconciliationResult reconciliation,
        ImportPreview preview,
        IReadOnlySet<int> importedRowIndexes,
        Account account,
        IReadOnlyCollection<BalanceEntry> accountEntries,
        IReadOnlyCollection<ExistingBooking> existingBookings)
    {
        var difference = reconciliation.Difference;
        var hints = new List<ReconciliationHint>();

        var skipped = preview.Rows.Where(r => r.CanImport && !importedRowIndexes.Contains(r.Index)).ToList();
        if (skipped.Count > 0)
        {
            Add(hints, difference, -skipped.Sum(r => r.Amount),
                $"{skipped.Count} Zeile(n) der Datei nicht übernommen (z. B. als mögliche Dublette abgewählt)");
        }

        var invalid = preview.Count(ImportRowStatus.Invalid);
        if (invalid > 0)
        {
            hints.Add(new ReconciliationHint($"{invalid} fehlerhafte Zeile(n) der Datei konnten nicht gelesen werden", 0, false));
        }

        var fileRows = preview.Rows.Where(r => r.Status != ImportRowStatus.Invalid).ToList();
        if (fileRows.Count > 0)
        {
            var first = fileRows.Min(r => r.BookingDate);
            var fileHashes = fileRows.Select(r => r.Hash).Concat(fileRows.Select(r => r.LegacyHash).OfType<string>()).ToHashSet();
            var foreign = existingBookings
                .Where(b => b.BookingDate >= first && b.BookingDate <= reconciliation.Date && b.BookingDate >= account.OpeningDate)
                .Where(b => b.ImportHash is null || !fileHashes.Contains(b.ImportHash))
                .ToList();
            if (foreign.Count > 0)
            {
                Add(hints, difference, foreign.Sum(b => b.Amount),
                    $"{foreign.Count} Buchung(en) im Zeitraum der Datei stammen nicht aus ihr (von Hand oder per Beleg-Import erfasst)");
            }

            if (preview.OpeningBalance is { } opening)
            {
                var before = BalanceCalculator.BalanceAt(account, accountEntries, first.AddDays(-1), includePending: false);
                Add(hints, difference, before - opening.Balance,
                    $"Saldo vor der ersten Zeile ({first.AddDays(-1):dd.MM.yyyy}) laut MoneyPenny {Money(before)}, laut Datei {Money(opening.Balance)}");
            }
        }

        return hints;
    }

    /// <summary>Fasst die Hinweise für eine Meldung zusammen; der Posten, der die Abweichung genau erklärt, steht vorn.</summary>
    public static string Describe(IReadOnlyList<ReconciliationHint> hints) =>
        string.Join(" ", hints.OrderByDescending(h => h.Explains).Select(h =>
            h.Explains ? $"Ursache gefunden: {h.Text} – das erklärt die Abweichung genau." : $"Außerdem: {h.Text}."));

    private static void Add(List<ReconciliationHint> hints, decimal difference, decimal effect, string text)
    {
        if (effect != 0)
        {
            hints.Add(new ReconciliationHint($"{text}: {Money(effect)}", effect, effect == difference));
        }
    }

    private static string Money(decimal value) => value.ToString("#,##0.00 €", German);
}
