using System.Globalization;
using System.Text.RegularExpressions;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Import.Receipts;

/// <summary>Betrag am Ende einer Bonzeile und der Text davor.</summary>
internal readonly record struct AmountLine(string Text, decimal Amount);

/// <summary>Menge × Einzelpreis aus Zeilen wie „2 x 0,79“ oder „0,512 kg x 2,49 EUR/kg“, optional mit Zeilenbetrag dahinter.</summary>
internal readonly record struct QuantityLine(decimal Quantity, decimal UnitPrice, decimal? Amount);

/// <summary>Menge × Einzelpreis aus dem Text einer Artikelzeile; <see cref="Text"/> ist der Name ohne diesen Teil.</summary>
internal readonly record struct InlineQuantity(string Text, decimal Quantity, decimal UnitPrice);

/// <summary>Lesehilfen für Bonzeilen – tolerant gegenüber typischen OCR-Fehlern wie „2, 38“ oder „0,25-“.</summary>
internal static partial class ReceiptWords
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static string Fold(string line) => AsciiFolding.ToUpperAscii(line);

    /// <summary>Die Wendung kommt als ganze Wörter vor („SUMME“ in „SUMME EUR“, nicht in „ZWISCHENSUMME“).</summary>
    public static bool ContainsWord(string foldedLine, string phrase)
    {
        var words = Words().Split(foldedLine).Where(w => w.Length > 0).ToArray();
        var parts = phrase.Split(' ');
        for (var i = 0; i + parts.Length <= words.Length; i++)
        {
            if (parts.Select((p, j) => words[i + j] == p).All(equal => equal))
            {
                return true;
            }
        }
        return false;
    }

    public static bool ContainsAny(string foldedLine, IEnumerable<string> phrases) => phrases.Any(p => ContainsWord(foldedLine, p));

    /// <summary>
    /// Behebt Verwechslungen der Texterkennung in Beträgen: „o, 73“/„O,49“ → 0, „l, 99“/„I,39“ → 1, „45 , 05“ ohne Leerzeichen
    /// vor dem Komma, „¯“ oder Gedankenstrich als Minus und ein verschlucktes Komma in der Preisspalte („O 94 A“ → „0,94 A“).
    /// Buchstaben werden nur ersetzt, wenn ein Komma mit zwei Ziffern folgt – Artikelnamen bleiben unberührt.
    /// </summary>
    public static string RepairOcr(string line)
    {
        var repaired = MinusLookalikes().Replace(line, "-");
        repaired = ZeroLookalike().Replace(repaired, "0");
        repaired = OneLookalike().Replace(repaired, "1");
        repaired = SpaceBeforeComma().Replace(repaired, ",");
        return MissingCommaInPriceColumn().Replace(repaired, m =>
            $"{TextLineBuilder.ColumnGap}{m.Groups["minus"].Value}{Digit(m.Groups["euro"].Value)},{m.Groups["cent"].Value}{m.Groups["tail"].Value}");
    }

    private static string Digit(string lookalike) => lookalike switch
    {
        "o" or "O" => "0",
        "l" or "I" => "1",
        _ => lookalike,
    };

    /// <summary>Mehr als ein Betrag in der Zeile – z. B. die Summenzeile der MwSt-Tabelle („Summe 2,95 42,10 45,05“).</summary>
    public static bool HasSeveralAmounts(string line) => AnyAmount().Count(line) > 1;

    /// <summary>
    /// Betrag am Zeilenende, auch mit Minus davor oder dahinter, „EUR“ oder „€“ und Steuerklasse („A“, „B“, „1“, „*“).
    /// </summary>
    public static AmountLine? TryAmount(string line)
    {
        var match = AmountAtEnd().Match(line);
        if (!match.Success)
        {
            return null;
        }
        var value = decimal.Parse($"{match.Groups["euro"].Value.Replace(".", "")},{match.Groups["cent"].Value}", German);
        var negative = match.Groups["minus"].Success || match.Groups["trailing"].Success;
        return new AmountLine(CleanText(match.Groups["text"].Value), negative ? -value : value);
    }

    public static QuantityLine? TryQuantity(string line)
    {
        var match = WeightPattern().Match(line) is { Success: true } weight ? weight : CountPattern().Match(line);
        if (!match.Success)
        {
            return null;
        }
        var rest = line[(match.Index + match.Length)..];
        return new QuantityLine(
            decimal.Parse(match.Groups["qty"].Value.Replace(" ", ""), German),
            decimal.Parse(match.Groups["unit"].Value.Replace(" ", ""), German),
            TryAmount(rest) is { } amount && amount.Text.Length == 0 ? amount.Amount : null);
    }

    /// <summary>
    /// Menge und Einzelpreis mitten im Artikeltext, mit Zeilenbetrag am Ende: „Kochkäse 1,99 € x 3 … 5,97“ oder
    /// „Kochkäse 3 x 1,99 … 5,97“. Nur wenn Menge × Einzelpreis den Zeilenbetrag ergibt – sonst gehört die Angabe zum Namen.
    /// </summary>
    public static InlineQuantity? TryInlineQuantity(string text, decimal lineAmount)
    {
        foreach (var match in new[] { UnitTimesCount().Match(text), CountTimesUnit().Match(text) }.Where(m => m.Success))
        {
            var quantity = ParseNumber(match.Groups["qty"].Value);
            var unitPrice = ParseNumber(match.Groups["unit"].Value);
            if (quantity > 0 && Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero) == Math.Abs(lineAmount))
            {
                return new InlineQuantity(WithoutFragment(text, match), quantity, unitPrice);
            }
        }
        return null;
    }

    /// <summary>
    /// Zeile ohne Zeilenbetrag: „Kochkäse 3 x 1,99“ – der Betrag am Ende ist dann der Einzelpreis, die Menge steht davor.
    /// Liefert Name, Menge und Einzelpreis; der Zeilenbetrag ist Menge × Einzelpreis.
    /// </summary>
    public static InlineQuantity? TryTrailingCount(string text, decimal unitPrice)
    {
        var match = CountBeforePrice().Match(text);
        return match.Success && ParseNumber(match.Groups["qty"].Value) is > 0 and var quantity
            ? new InlineQuantity(WithoutFragment(text, match), quantity, unitPrice)
            : null;
    }

    /// <summary>
    /// Zeile, die mit Einzelpreis × Menge endet und keinen Zeilenbetrag hat: „Kochkäse 1,99 € x 3“. Der Zeilenbetrag ist das Produkt.
    /// </summary>
    public static InlineQuantity? TryUnitTimesCountAtEnd(string line)
    {
        var match = UnitTimesCountAtEnd().Match(line.Replace(TextLineBuilder.ColumnGap, " "));
        return match.Success && ParseNumber(match.Groups["qty"].Value) is > 0 and var quantity
            ? new InlineQuantity(CleanText(match.Groups["text"].Value), quantity, ParseNumber(match.Groups["unit"].Value))
            : null;
    }

    private static decimal ParseNumber(string value) => decimal.Parse(value.Replace(" ", ""), German);

    private static string WithoutFragment(string text, Match match) =>
        CleanText(text.Remove(match.Index, match.Length));

    /// <summary>
    /// Kaufdatum in dieser Reihenfolge: der TSE-Zeitstempel (deutsche Kassen drucken ihn, in UTC), dann ein Datum mit Uhrzeit in
    /// derselben Zeile (Kaufzeitpunkt statt Mindesthaltbarkeit), dann das erste übrige. Zeilen mit Zeitspannen („Aktion vom 30.11.
    /// bis 05.12.2026“) zählen nicht – sonst würde ein Werbetext zum Kaufdatum.
    /// </summary>
    public static DateOnly? FindDate(IReadOnlyList<string> lines)
    {
        if (FindTseDate(lines) is { } signed)
        {
            return signed;
        }
        var candidates = lines
            .Where(line => !DateRangeWords().IsMatch(line))
            .SelectMany(line => DatePattern().Matches(line).Select(m => (Date: ParseDate(m), WithTime: TimePattern().IsMatch(line))))
            .Where(c => c.Date is not null)
            .ToList();
        return candidates.FirstOrDefault(c => c.WithTime).Date ?? candidates.FirstOrDefault().Date;
    }

    /// <summary>„2026-11-07T16:54:24.000Z“: Beginn der Transaktion laut TSE, in UTC – umgerechnet in deutsche Zeit.</summary>
    private static DateOnly? FindTseDate(IReadOnlyList<string> lines)
    {
        foreach (var match in lines.Select(line => TseTimestamp().Match(line)).Where(m => m.Success))
        {
            if (DateTime.TryParseExact(match.Value[..16], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
            {
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, GermanTime.Value));
            }
        }
        return null;
    }

    private static readonly Lazy<TimeZoneInfo> GermanTime = new(() =>
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Local;
        }
    });

    public static bool HasLetters(string text, int minimum = 2) => text.Count(char.IsLetter) >= minimum;

    private static DateOnly? ParseDate(Match m)
    {
        var year = int.Parse(m.Groups["y"].Value);
        year = year < 100 ? 2000 + year : year;
        var month = int.Parse(m.Groups["m"].Value);
        var day = int.Parse(m.Groups["d"].Value);
        return month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
    }

    /// <summary>Spaltenabstand wird zu einem Leerzeichen, Steuerklassen und Satzzeichen am Rand fallen weg.</summary>
    private static string CleanText(string text) =>
        string.Join(' ', text.Replace(TextLineBuilder.ColumnGap, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '*', ':');

    [GeneratedRegex(@"[^A-Z0-9%]+")]
    private static partial Regex Words();

    [GeneratedRegex(@"^(?<text>.*?)\s*(?<minus>-)?\s*(?<euro>\d{1,3}(?:\.\d{3})+|\d{1,5}),\s?(?<cent>\d{2})(?<trailing>-)?(?:\s*(?:EUR|€))?(?:\s+(?![xX×]\b)[A-Za-z0-9*]{1,2}){0,2}\s*$")]
    private static partial Regex AmountAtEnd();

    [GeneratedRegex(@"^\s*(?<qty>\d{1,3})\s*(?:Stk\.?|St\.?)?\s*[xX×*]\s*(?<unit>\d{1,4},\s?\d{2})")]
    private static partial Regex CountPattern();

    [GeneratedRegex(@"^\s*(?<qty>\d{1,3},\s?\d{2,3})\s*kg\s*[xX×*]\s*(?<unit>\d{1,4},\s?\d{2})\s*(?:EUR|€)?\s*/\s*kg", RegexOptions.IgnoreCase)]
    private static partial Regex WeightPattern();

    /// <summary>„28.11.26“ oder „28.11.2026“; mit vierstelligem Jahr auch mit Komma, wie die OCR einen Punkt oft liest („28,11.2026“).</summary>
    [GeneratedRegex(@"(?<unit>\d{1,4},\s?\d{2})\s*(?:€|EUR)?\s*[xX×*]\s*(?<qty>\d{1,3}(?:,\d{1,3})?)(?![\d,])", RegexOptions.IgnoreCase)]
    private static partial Regex UnitTimesCount();

    [GeneratedRegex(@"(?<![\d,])(?<qty>\d{1,3}(?:,\d{1,3})?)\s*(?:Stk\.?|St\.?)?\s*[xX×*]\s*(?<unit>\d{1,4},\s?\d{2})\s*(?:€|EUR)?", RegexOptions.IgnoreCase)]
    private static partial Regex CountTimesUnit();

    [GeneratedRegex(@"^(?<text>.*?\p{L}.*?)\s+(?<unit>\d{1,4},\s?\d{2})\s*(?:€|EUR)?\s*[xX×*]\s*(?<qty>\d{1,3}(?:,\d{1,3})?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UnitTimesCountAtEnd();

    /// <summary>„… 3 x“ bzw. „… 3 Stk x“ am Ende des Textes vor dem Betrag.</summary>
    [GeneratedRegex(@"(?<![\d,])(?<qty>\d{1,3})\s*(?:Stk\.?|St\.?)?\s*[xX×*]\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex CountBeforePrice();

    [GeneratedRegex(@"\b(?<d>\d{1,2})\.(?<m>\d{1,2})\.(?<y>\d{4}|\d{2})\b|\b(?<d>\d{1,2})[.,](?<m>\d{1,2})[.,](?<y>20\d{2})\b")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\b\d{1,2}:\d{2}\b")]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"\b20\d{2}-\d{2}-\d{2}T\d{2}:\d{2}")]
    private static partial Regex TseTimestamp();

    [GeneratedRegex(@"\b(?:bis|vom|gültig|gueltig|Aktionszeitraum)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DateRangeWords();

    [GeneratedRegex(@"[¯–—]")]
    private static partial Regex MinusLookalikes();

    [GeneratedRegex(@"(?<=^|[\s-])[oO](?=\s?,\s?\d{2}(?!\d))")]
    private static partial Regex ZeroLookalike();

    [GeneratedRegex(@"(?<=^|[\s-])[lI](?=\s?,\s?\d{2}(?!\d))")]
    private static partial Regex OneLookalike();

    [GeneratedRegex(@"(?<=\d)\s+,(?=\s?\d{2}(?!\d))")]
    private static partial Regex SpaceBeforeComma();

    /// <summary>Preisspalte am Zeilenende aus einer Ziffer, Leerzeichen und zwei Ziffern, ggf. mit Minus und Steuerklasse.</summary>
    [GeneratedRegex(@"\s{2,}(?<minus>-\s?)?(?<euro>[0-9oOlI])\s(?<cent>\d{2})(?<tail>(?:\s+[A-Z*])?\s*)$")]
    private static partial Regex MissingCommaInPriceColumn();

    [GeneratedRegex(@"\d,\s?\d{2}(?!\d)")]
    private static partial Regex AnyAmount();
}
