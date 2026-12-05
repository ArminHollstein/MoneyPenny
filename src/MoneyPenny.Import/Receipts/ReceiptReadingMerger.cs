using System.Globalization;
using System.Text.RegularExpressions;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.Import.Receipts;

/// <summary>
/// Führt mehrere Lesarten desselben Bons zusammen. Die Texterkennung verschluckt je Bildgröße andere Ziffern („1,“ statt
/// „1,17“): Eine Zeile der ersten Lesart ohne vollständigen Preis bekommt ihn aus einer anderen Lesart, die dieselbe Zeile
/// (gleicher Name, an passender Stelle) vollständig gelesen hat. Die Stelle wird je Lesart mitgeführt, damit gleichnamige
/// Zeilen wie mehrere „Preisvorteil“ einander der Reihe nach zugeordnet werden.
/// </summary>
internal static partial class ReceiptReadingMerger
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>So viele Zeilen weiter darf die passende Zeile stehen – andere Lesarten haben mal eine Zeile mehr, mal weniger.</summary>
    private const int SearchWindow = 6;

    /// <summary>Namen gelten als gleich, wenn höchstens jeder fünfte Buchstabe anders gelesen ist („Apfel gron“ ↔ „Apfel grün“).</summary>
    private const double MinSimilarity = 0.8;

    private const int MinKeyLength = 3;

    public static ReceiptText Merge(IReadOnlyList<ReceiptText> readings)
    {
        if (readings.Count == 0)
        {
            return new ReceiptText([], ReceiptTextSource.Ocr);
        }
        var lines = Prepare(readings[0]);
        foreach (var other in readings.Skip(1))
        {
            FillMissingAmounts(lines, Prepare(other));
        }
        return readings[0] with { Lines = lines };
    }

    private static List<string> Prepare(ReceiptText text) =>
        text.Lines.Select(l => ReceiptWords.RepairOcr(l.Trim())).Where(l => l.Length > 0).ToList();

    private static void FillMissingAmounts(List<string> lines, List<string> other)
    {
        var next = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var key = NameKey(lines[i]);
            if (key.Length < MinKeyLength || FindMatch(key, other, next) is not { } match)
            {
                continue;
            }
            next = match + 1;
            if (NeedsAmount(lines[i]) && CompleteAmount(other[match]) is { } amount)
            {
                lines[i] = Name(lines[i]) + TextLineBuilder.ColumnGap + amount.ToString("0.00", German);
            }
        }
    }

    private static int? FindMatch(string key, List<string> other, int from)
    {
        for (var j = from; j < Math.Min(other.Count, from + SearchWindow); j++)
        {
            if (Similarity(key, NameKey(other[j])) >= MinSimilarity)
            {
                return j;
            }
        }
        return null;
    }

    /// <summary>Zeile mit Text, aber ohne lesbaren Preis und ohne Mengenangabe.</summary>
    private static bool NeedsAmount(string line) =>
        ReceiptWords.HasLetters(line) && ReceiptWords.TryQuantity(line) is null && ReceiptWords.TryAmount(line) is null
        && ReceiptWords.TryUnitTimesCountAtEnd(line) is null;

    /// <summary>Preis einer Artikel- oder Rabattzeile; reine Betrags- und Mengenzeilen zählen nicht.</summary>
    private static decimal? CompleteAmount(string line) =>
        ReceiptWords.TryQuantity(line) is null && ReceiptWords.TryAmount(line) is { } amount && ReceiptWords.HasLetters(amount.Text)
            ? amount.Amount
            : null;

    /// <summary>Linke Spalte ohne angefangenen Preis („Apfel 1,“ → „Apfel“).</summary>
    private static string Name(string line) =>
        IncompleteAmountAtEnd().Replace(line.Split(TextLineBuilder.ColumnGap)[0], "").Trim();

    private static string NameKey(string line) =>
        new(ReceiptWords.Fold(Name(line)).Where(char.IsLetter).ToArray());

    private static double Similarity(string a, string b) =>
        b.Length == 0 ? 0 : 1 - (double)Distance(a, b) / Math.Max(a.Length, b.Length);

    /// <summary>Levenshtein-Abstand: Anzahl eingefügter, gelöschter oder ersetzter Buchstaben.</summary>
    private static int Distance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(Math.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
            previous = current;
        }
        return previous[b.Length];
    }

    [GeneratedRegex(@"\s+-?\s?(?:[0-9oOlI]{1,3},\s?\d{0,2}|\d{1,2})\s*$")]
    private static partial Regex IncompleteAmountAtEnd();
}
