namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Tags als Eingabetext („Urlaub, Auto“): Zerlegen und Anhängen, gemeinsam für Einzel- und Mehrfach-Editor.</summary>
public static class TagText
{
    public static IReadOnlyList<string> Parse(string text) =>
        text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Hängt den Tag an, sofern er (ohne Beachtung der Schreibweise) noch nicht im Text steht.</summary>
    public static string Append(string text, string tag)
    {
        var tags = Parse(text).ToList();
        if (!tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase))
        {
            tags.Add(tag);
        }
        return string.Join(", ", tags);
    }
}
