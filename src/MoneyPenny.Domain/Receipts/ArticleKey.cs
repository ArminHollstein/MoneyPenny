using System.Text;
using System.Text.RegularExpressions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Vergleichsschlüssel eines Bontexts: Großschreibung, Umlaute ausgeschrieben, Satzzeichen als Trenner, Packungsgrößen und
/// Stückangaben am Ende entfernt. So finden „JA! H-Milch 1,5% 1L“ und „JA H-MILCH 1,5% 1 L“ denselben Artikel; der Fettgehalt
/// (1,5 % gegenüber 3,5 %) bleibt aber unterscheidend.
/// </summary>
public static partial class ArticleKey
{
    public static string Normalize(string? receiptText)
    {
        if (string.IsNullOrWhiteSpace(receiptText))
        {
            return "";
        }

        var words = Words(AsciiFolding.ToUpperAscii(receiptText)).ToList();
        TrimTrailingQuantities(words);
        return string.Join(' ', words);
    }

    /// <summary>Mehrere Angaben hintereinander („6X1,5L PFAND“ nicht, aber „500G 1ST“); das erste Wort bleibt immer.</summary>
    private static void TrimTrailingQuantities(List<string> words)
    {
        var trimmed = true;
        while (trimmed && words.Count > 1)
        {
            trimmed = RemoveTrailingQuantity(words);
        }
    }

    /// <summary>Buchstaben, Ziffern, „%“ sowie Komma und Punkt zwischen Ziffern (1,5) gehören zum Wort, alles andere trennt.</summary>
    private static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var decimalSeparator = c is ',' or '.' && word.Length > 0 && char.IsDigit(word[^1]) && i + 1 < text.Length && char.IsDigit(text[i + 1]);
            if (char.IsLetterOrDigit(c) || c == '%' || decimalSeparator)
            {
                word.Append(c == '.' ? ',' : c);
            }
            else if (word.Length > 0)
            {
                yield return word.ToString();
                word.Clear();
            }
        }
        if (word.Length > 0)
        {
            yield return word.ToString();
        }
    }

    /// <summary>
    /// Entfernt „1L“, „500G“, „6X1,5L“ oder „10ER“ am Ende, ebenso eine Einheit samt Zahl davor („1 L“) oder eine einzelne
    /// Einheit („STK“). Eine nackte Zahl am Ende bleibt – sie kann zum Namen gehören.
    /// </summary>
    private static bool RemoveTrailingQuantity(List<string> words)
    {
        var last = words[^1];
        if (Quantity().IsMatch(last))
        {
            words.RemoveAt(words.Count - 1);
            return true;
        }
        if (!Unit().IsMatch(last))
        {
            return false;
        }
        words.RemoveAt(words.Count - 1);
        if (words.Count > 1 && Number().IsMatch(words[^1]))
        {
            words.RemoveAt(words.Count - 1);
        }
        return true;
    }

    [GeneratedRegex(@"^(\d+X)?\d+(,\d+)?(G|KG|MG|L|ML|CL|STK|ST|STUECK|ER)$")]
    private static partial Regex Quantity();

    [GeneratedRegex(@"^(G|KG|ML|L|CL|STK|ST|STUECK)$")]
    private static partial Regex Unit();

    [GeneratedRegex(@"^\d+(,\d+)?$")]
    private static partial Regex Number();
}
