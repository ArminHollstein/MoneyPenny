namespace MoneyPenny.Domain.Counterparties;

/// <summary>Reine Logik rund um Empfänger-Websites: Schlüssel, URL-Prüfung und Suchadresse.</summary>
public static class CounterpartyWeb
{
    private const int MaxQueryLength = 60;

    /// <summary>Gleiche Empfänger in anderer Groß-/Kleinschreibung oder mit überzähligen Leerzeichen teilen sich einen Schlüssel.</summary>
    public static string KeyOf(string counterparty) => CollapseWhitespace(counterparty).ToUpperInvariant();

    /// <summary>Ergänzt fehlendes <c>https://</c> und lässt nur http/https mit Host zu.</summary>
    public static bool TryNormalizeUrl(string? input, out string url)
    {
        url = "";
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text) || text.Any(char.IsWhiteSpace))
        {
            return false;
        }
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !uri.Host.Contains('.'))
        {
            return false;
        }

        url = uri.AbsoluteUri;
        return true;
    }

    /// <summary>Google-Suche nach dem Empfänger; ohne Empfänger nach dem (gekürzten) Verwendungszweck. <c>null</c>, wenn beides leer ist.</summary>
    public static string? SearchUrl(string? counterparty, string? purpose)
    {
        var query = !string.IsNullOrWhiteSpace(counterparty) ? counterparty : purpose;
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var text = CollapseWhitespace(query);
        if (text.Length > MaxQueryLength)
        {
            text = text[..MaxQueryLength].TrimEnd();
        }
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(text);
    }

    private static string CollapseWhitespace(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
