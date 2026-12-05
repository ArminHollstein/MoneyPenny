using System.Text;
using System.Text.RegularExpressions;

namespace MoneyPenny.Mcp.Masking;

/// <summary>Kürzt IBANs: Länderkennung, Prüfziffern und die letzten vier Stellen bleiben, der Rest wird zu <c>*</c>.</summary>
internal static partial class IbanMasker
{
    private const int KeepAtStart = 4;
    private const int KeepAtEnd = 4;

    /// <summary>„DE89 3704 0044 0532 0130 00“ → „DE89 **** **** **** **30 00“; <c>null</c> bei leerer Eingabe.</summary>
    public static string? Mask(string? iban)
    {
        var compact = new string((iban ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (compact.Length == 0)
        {
            return null;
        }
        if (compact.Length <= KeepAtStart + KeepAtEnd)
        {
            return new string('*', compact.Length);
        }

        var masked = new StringBuilder(compact.Length + compact.Length / 4);
        for (var i = 0; i < compact.Length; i++)
        {
            if (i > 0 && i % 4 == 0)
            {
                masked.Append(' ');
            }
            masked.Append(i < KeepAtStart || i >= compact.Length - KeepAtEnd ? compact[i] : '*');
        }
        return masked.ToString();
    }

    /// <summary>Ersetzt jede IBAN im Text durch die gekürzte Form.</summary>
    public static string MaskAllIn(string text) => Pattern().Replace(text, m => Mask(m.Value)!);

    // Lookarounds statt \b: IBANs stehen auch direkt hinter „_“ oder Ziffern von Referenzen.
    [GeneratedRegex(@"(?<![0-9A-Z])[A-Z]{2}\d{2}(?: ?[0-9A-Z]{4}){3,7}(?: ?[0-9A-Z]{1,3})?(?![0-9A-Z])")]
    private static partial Regex Pattern();
}
