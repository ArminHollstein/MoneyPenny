using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Händlerformat für Kassenbons anlegen oder ändern. Ein mitgeliefertes Format wird nicht verändert; der Dialog speichert
/// dann eine eigene Kopie, die beim Einlesen Vorrang hat. Wörter stehen durch Komma getrennt; leere Felder heißen „nur
/// Standardwörter“.
/// </summary>
public sealed partial class ReceiptProfileEditorViewModel(ReceiptProfileService profiles) : EditorViewModel
{
    private static readonly char[] Separators = [',', ';', '\n', '\r'];

    private int? _id;

    public override string Title => _id is not null ? "Kassenbon-Format bearbeiten" : IsCopy ? "Kassenbon-Format anpassen" : "Neues Kassenbon-Format";
    public override double DialogWidth => 620;

    /// <summary>Vorlage war ein mitgeliefertes Format – gespeichert wird eine eigene Kopie.</summary>
    public bool IsCopy { get; private set; }

    public int? SavedId { get; private set; }

    public string DefaultTotalText { get; } = Standard(ReceiptVocabulary.TotalLabels);
    public string DefaultDiscountText { get; } = Standard(ReceiptVocabulary.DiscountLabels);
    public string DefaultDepositText { get; } = Standard(ReceiptVocabulary.DepositLabels);
    public string DefaultNoiseText { get; } = Standard(ReceiptVocabulary.NoiseLabels);

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string KeywordsText { get; set; } = "";

    [ObservableProperty]
    public partial string TotalLabelsText { get; set; } = "";

    [ObservableProperty]
    public partial string DiscountLabelsText { get; set; } = "";

    [ObservableProperty]
    public partial string DepositLabelsText { get; set; } = "";

    [ObservableProperty]
    public partial string NoiseLabelsText { get; set; } = "";

    /// <param name="profile">Zu bearbeitendes eigenes Format; ein mitgeliefertes wird als Kopie geöffnet.</param>
    /// <param name="template">Vorbelegung für ein neues Format, z. B. aus dem Kopf eines Bons.</param>
    public void Initialize(ReceiptProfile? profile, ReceiptProfileInput? template = null)
    {
        IsCopy = profile?.IsBuiltIn == true;
        _id = IsCopy ? null : profile?.Id;
        var values = profile is not null ? ReceiptProfileInput.From(profile) : template;
        Name = values?.Name ?? "";
        KeywordsText = Join(values?.Keywords);
        TotalLabelsText = Join(values?.TotalLabels);
        DiscountLabelsText = Join(values?.DiscountLabels);
        DepositLabelsText = Join(values?.DepositLabels);
        NoiseLabelsText = Join(values?.NoiseLabels);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(IsCopy));
    }

    protected override async Task SaveCoreAsync() => SavedId = await profiles.SaveAsync(_id, new ReceiptProfileInput(
        Name, Split(KeywordsText), Split(TotalLabelsText), Split(DiscountLabelsText), Split(DepositLabelsText), Split(NoiseLabelsText)));

    private static string Join(IEnumerable<string>? words) => string.Join(", ", words ?? []);

    private static List<string> Split(string text) =>
        text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string Standard(IEnumerable<string> words) => "Standard: " + string.Join(", ", words);
}
