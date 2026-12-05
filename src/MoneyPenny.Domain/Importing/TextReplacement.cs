using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Importing;

/// <summary>
/// Gemerkte Korrektur eines beschädigten Wortes (z. B. "M�ller" → "Müller"),
/// die bei künftigen Importen automatisch angewandt wird.
/// </summary>
public class TextReplacement : Entity
{
    public string Search { get; set; } = "";
    public string Replacement { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
