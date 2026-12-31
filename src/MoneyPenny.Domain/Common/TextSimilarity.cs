namespace MoneyPenny.Domain.Common;

/// <summary>Unscharfer Textvergleich über den Levenshtein-Abstand – für Lesefehler der Texterkennung.</summary>
public static class TextSimilarity
{
    /// <summary>1 = gleich, 0 = nichts gemeinsam: Anteil der Buchstaben, die nicht geändert werden müssen.</summary>
    public static double Ratio(string a, string b) =>
        a.Length == 0 || b.Length == 0 ? 0 : 1 - (double)Distance(a, b) / Math.Max(a.Length, b.Length);

    /// <summary>Levenshtein-Abstand: Anzahl eingefügter, gelöschter oder ersetzter Buchstaben.</summary>
    public static int Distance(string a, string b)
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
}
