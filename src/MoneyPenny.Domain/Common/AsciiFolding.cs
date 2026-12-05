using System.Globalization;
using System.Text;

namespace MoneyPenny.Domain.Common;

/// <summary>Großschreibung mit ausgeschriebenen Umlauten und ohne Akzente – Grundlage für Vergleichsschlüssel.</summary>
public static class AsciiFolding
{
    /// <summary><c>Bäckerei Müßig, Café</c> → <c>BAECKEREI MUESSIG, CAFE</c>.</summary>
    public static string ToUpperAscii(string text)
    {
        var spelledOut = text.ToUpperInvariant()
            .Replace("Ä", "AE").Replace("Ö", "OE").Replace("Ü", "UE").Replace("ß", "SS").Replace("ẞ", "SS");
        var builder = new StringBuilder(spelledOut.Length);
        foreach (var c in spelledOut.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }
        return builder.ToString();
    }
}
