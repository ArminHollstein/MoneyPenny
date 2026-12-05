using System.Numerics;
using System.Text;

namespace MoneyPenny.Domain.Banking;

public static class Iban
{
    /// <summary>Entfernt Leerzeichen, wandelt in Großbuchstaben und prüft die Prüfziffer (ISO 13616, Mod 97).</summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var compact = new string(input.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        if (compact.Length is < 15 or > 34 || !compact.All(char.IsAsciiLetterOrDigit)
            || !char.IsAsciiLetter(compact[0]) || !char.IsAsciiLetter(compact[1])
            || !char.IsAsciiDigit(compact[2]) || !char.IsAsciiDigit(compact[3]))
        {
            return false;
        }

        if (Mod97(compact[4..] + compact[..4]) != 1)
        {
            return false;
        }

        normalized = compact;
        return true;
    }

    public static string Format(string? iban)
    {
        if (string.IsNullOrEmpty(iban))
        {
            return "";
        }

        var sb = new StringBuilder();
        for (var i = 0; i < iban.Length; i++)
        {
            if (i > 0 && i % 4 == 0)
            {
                sb.Append(' ');
            }
            sb.Append(iban[i]);
        }
        return sb.ToString();
    }

    private static int Mod97(string rearranged)
    {
        var digits = new StringBuilder();
        foreach (var c in rearranged)
        {
            digits.Append(char.IsAsciiDigit(c) ? c.ToString() : (c - 'A' + 10).ToString());
        }
        return (int)(BigInteger.Parse(digits.ToString()) % 97);
    }
}
