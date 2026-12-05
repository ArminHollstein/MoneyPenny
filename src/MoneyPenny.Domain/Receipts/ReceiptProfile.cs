using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Receipts;

/// <summary>
/// Händlerformat für Kassenbons als Daten – lässt sich in der App anlegen, ohne die App neu zu bauen. Es nennt die
/// Erkennungswörter des Händlers und ergänzt das Standardvokabular (<see cref="ReceiptVocabulary"/>) um eigene Wörter für
/// Rabatt, Pfand und Nebenzeilen. Summenwörter ersetzen den Standard, wenn welche angegeben sind (manche Händler drucken
/// „Summe“ auch in der MwSt-Tabelle). Mitgelieferte Formate (<see cref="BuiltInReceiptProfiles"/>) stehen nur im Code.
/// </summary>
public class ReceiptProfile : Entity
{
    private const int MinKeywordLength = 3;

    /// <summary>Name des Formats, zugleich der Händlername im Bon-Dialog.</summary>
    public string Name { get; private set; } = "";

    /// <summary>Woran der Bon zu erkennen ist: Name im Kopf, Fußzeile, Webadresse. Eines genügt.</summary>
    public List<string> Keywords { get; private set; } = [];

    /// <summary>Ersetzen die Standard-Summenwörter, wenn nicht leer.</summary>
    public List<string> TotalLabels { get; private set; } = [];

    public List<string> DiscountLabels { get; private set; } = [];
    public List<string> DepositLabels { get; private set; } = [];
    public List<string> NoiseLabels { get; private set; } = [];

    /// <summary>Mitgeliefert, nicht gespeichert und nicht änderbar; zum Anpassen kopieren.</summary>
    public bool IsBuiltIn { get; private init; }

    public static ReceiptProfile Create(string name, IEnumerable<string> keywords, IEnumerable<string>? totalLabels = null,
        IEnumerable<string>? discountLabels = null, IEnumerable<string>? depositLabels = null, IEnumerable<string>? noiseLabels = null)
    {
        var profile = new ReceiptProfile();
        profile.Update(name, keywords, totalLabels, discountLabels, depositLabels, noiseLabels);
        return profile;
    }

    internal static ReceiptProfile BuiltIn(string name, IEnumerable<string> keywords, IEnumerable<string>? discountLabels = null) => new()
    {
        Name = name,
        Keywords = ReceiptVocabulary.NormalizeAll(keywords),
        DiscountLabels = ReceiptVocabulary.NormalizeAll(discountLabels),
        IsBuiltIn = true,
    };

    public void Update(string name, IEnumerable<string> keywords, IEnumerable<string>? totalLabels = null,
        IEnumerable<string>? discountLabels = null, IEnumerable<string>? depositLabels = null, IEnumerable<string>? noiseLabels = null)
    {
        if (IsBuiltIn)
        {
            throw new DomainException("Mitgelieferte Formate lassen sich nicht ändern – bitte kopieren und die Kopie anpassen.");
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Bitte einen Namen für das Format eingeben, z. B. den Händler.");
        }
        var words = ReceiptVocabulary.NormalizeAll(keywords);
        if (words.Count == 0)
        {
            throw new DomainException("Bitte mindestens ein Erkennungswort angeben – ein Wort, das nur auf Bons dieses Händlers steht, z. B. sein Name.");
        }
        if (words.FirstOrDefault(w => w.Length < MinKeywordLength) is { } tooShort)
        {
            throw new DomainException($"Das Erkennungswort „{tooShort}“ ist zu kurz – es würde auf fast jeden Bon passen.");
        }
        Name = name.Trim();
        Keywords = words;
        TotalLabels = ReceiptVocabulary.NormalizeAll(totalLabels);
        DiscountLabels = ReceiptVocabulary.NormalizeAll(discountLabels);
        DepositLabels = ReceiptVocabulary.NormalizeAll(depositLabels);
        NoiseLabels = ReceiptVocabulary.NormalizeAll(noiseLabels);
    }
}

/// <summary>Mit der App ausgelieferte Händlerformate; Verbesserungen kommen mit jedem Update an.</summary>
public static class BuiltInReceiptProfiles
{
    public static IReadOnlyList<ReceiptProfile> All { get; } =
    [
        // „zu zahlen“ statt „Summe“ ist schon Standard; Rabatte auch als „Lidl Plus“, Gewichtsware mit eigener Zeile.
        ReceiptProfile.BuiltIn("Lidl", ["LIDL"], discountLabels: ["LIDL PLUS"]),
        ReceiptProfile.BuiltIn("Aldi", ["ALDI"]),
        // Die Bons unterscheiden sich je Kaufmann, daher nur das Standardvokabular.
        ReceiptProfile.BuiltIn("Edeka", ["EDEKA"]),
    ];
}
