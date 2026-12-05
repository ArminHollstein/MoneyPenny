using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Eine Bon-Datei, die schon übernommen oder bewusst ignoriert wurde – erkannt am Inhalt (SHA-256), damit derselbe Bon aus dem
/// überwachten Ordner nicht erneut angeboten wird, auch nicht nach Umbenennen oder erneutem Hochladen.
/// </summary>
public class ReceiptFile : Entity
{
    public string Hash { get; set; } = "";

    /// <summary>Der daraus übernommene Bon; <c>null</c> = vom Nutzer als „kein Kassenbon“ ignoriert.</summary>
    public int? ReceiptId { get; set; }
    public Receipt? Receipt { get; set; }

    public DateTime RecordedAt { get; set; }

    public bool IsIgnored => ReceiptId is null && Receipt is null;
}
