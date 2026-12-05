using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.App.ViewModels;

/// <summary>
/// Spaltenzuordnung in der Importvorschau: zeigt je Zielfeld die gewählte Spalte samt Beispielwert,
/// lässt sie ändern und verlangt bei einer neuen Kopfzeile eine ausdrückliche Bestätigung.
/// </summary>
public sealed partial class ImportMappingViewModel : ObservableObject
{
    private const int SampleLength = 40;
    private static readonly ColumnOption NoColumn = new(null, "— nicht vorhanden —");

    private readonly Dictionary<ColumnMappingViewModel, Func<CsvColumns, int?>> _readers = [];
    private Func<CsvColumns> _build = () => new CsvColumns();
    private bool _loading;

    /// <summary>Der Nutzer hat eine Spalte umgestellt; die Vorschau muss neu berechnet werden.</summary>
    public event Action? Changed;

    public ObservableCollection<ColumnOption> Columns { get; } = [];
    public ObservableCollection<ColumnMappingViewModel> Fields { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RequiresConfirmation), nameof(CanImport), nameof(StatusText))]
    public partial bool IsConfirmed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImport))]
    public partial bool IsAccepted { get; set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public bool RequiresConfirmation => !IsConfirmed;
    public bool CanImport => IsConfirmed || IsAccepted;

    public string StatusText => IsConfirmed
        ? "Spaltenzuordnung: bekannte Kopfzeile, Zuordnung bestätigt"
        : "Spaltenzuordnung: neue oder geänderte Kopfzeile – bitte prüfen";

    public CsvColumns CurrentColumns => _build();

    /// <summary>Übernimmt die Zuordnung einer neuen Vorschau. <paramref name="keepAcceptance"/>: Nutzer hat nur umgestellt.</summary>
    public void Load(ImportMapping mapping, bool keepAcceptance)
    {
        _loading = true;
        try
        {
            // Spaltenliste neu aufbauen, wenn sich Kopfzeile oder Beschriftung (z. B. nach Umlaut-Korrektur) ändert.
            var labelsChanged = !Columns.Skip(1).Select(c => c.Label).SequenceEqual(Labels(mapping));
            if (!keepAcceptance || labelsChanged)
            {
                BuildColumnOptions(mapping);
                BuildFields(mapping.AmountMode);
            }
            foreach (var (field, read) in _readers)
            {
                field.Selected = Columns.FirstOrDefault(c => c.Index == read(mapping.Columns)) ?? NoColumn;
            }

            IsConfirmed = mapping.IsConfirmed;
            if (!keepAcceptance)
            {
                IsAccepted = false;
                IsExpanded = !mapping.IsConfirmed;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void BuildColumnOptions(ImportMapping mapping)
    {
        Columns.Clear();
        Columns.Add(NoColumn);
        foreach (var (label, index) in Labels(mapping).Select((label, i) => (label, i)))
        {
            Columns.Add(new ColumnOption(index, label));
        }
    }

    /// <summary>Beschriftungen "Nr: Spaltenname – „Beispielwert“", mit korrigierten Umlauten.</summary>
    private static IEnumerable<string> Labels(ImportMapping mapping)
    {
        for (var i = 0; i < mapping.DisplayHeader.Count; i++)
        {
            var sample = i < mapping.SampleValues.Count ? mapping.SampleValues[i] : "";
            if (sample.Length > SampleLength)
            {
                sample = sample[..SampleLength] + "…";
            }
            var name = mapping.DisplayHeader[i].Length > 0 ? mapping.DisplayHeader[i] : $"Spalte {i + 1}";
            yield return sample.Length > 0 ? $"{i + 1}: {name}  –  „{sample}“" : $"{i + 1}: {name}";
        }
    }

    private void BuildFields(AmountMode amountMode)
    {
        foreach (var field in Fields)
        {
            field.PropertyChanged -= OnFieldChanged;
        }
        Fields.Clear();
        _readers.Clear();

        var bookingDate = Add("Buchungsdatum", true, c => c.BookingDate);
        var valueDate = Add("Wertstellung", false, c => c.ValueDate);
        var counterparty = Add("Empfänger/Auftraggeber", false, c => c.Counterparty);
        var purpose = Add("Verwendungszweck", false, c => c.Purpose);
        var bookingText = Add("Buchungstext", false, c => c.BookingText);
        var notes = Add("Notiz", false, c => c.Notes);
        var iban = Add("IBAN Gegenseite", false, c => c.CounterpartyIban);
        var amount = amountMode == AmountMode.SingleSigned ? Add("Betrag", true, c => c.Amount) : null;
        var debit = amountMode == AmountMode.DebitCredit ? Add("Soll (Ausgang)", true, c => c.Debit) : null;
        var credit = amountMode == AmountMode.DebitCredit ? Add("Haben (Eingang)", true, c => c.Credit) : null;
        var balance = Add("Saldo nach Buchung", false, c => c.Balance);

        _build = () => new CsvColumns
        {
            BookingDate = bookingDate.Selected?.Index,
            ValueDate = valueDate.Selected?.Index,
            Counterparty = counterparty.Selected?.Index,
            Purpose = purpose.Selected?.Index,
            BookingText = bookingText.Selected?.Index,
            Notes = notes.Selected?.Index,
            CounterpartyIban = iban.Selected?.Index,
            Amount = amount?.Selected?.Index,
            Debit = debit?.Selected?.Index,
            Credit = credit?.Selected?.Index,
            Balance = balance.Selected?.Index,
        };
    }

    private ColumnMappingViewModel Add(string label, bool required, Func<CsvColumns, int?> read)
    {
        var field = new ColumnMappingViewModel(label, required);
        field.PropertyChanged += OnFieldChanged;
        Fields.Add(field);
        _readers[field] = read;
        return field;
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_loading && e.PropertyName == nameof(ColumnMappingViewModel.Selected))
        {
            Changed?.Invoke();
        }
    }
}
