using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed record ColumnOption(int? Index, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Eine Zuordnung "Zielfeld ← Spalte" im Profil-Editor.</summary>
public sealed partial class ColumnMappingViewModel(string label, bool required) : ObservableObject
{
    public string Label { get; } = required ? label + " *" : label;

    [ObservableProperty]
    public partial ColumnOption? Selected { get; set; }
}

public sealed partial class ImportProfileEditorViewModel(ImportProfileService profiles) : EditorViewModel
{
    private const int FallbackColumnCount = 12;
    private static readonly ColumnOption NoColumn = new(null, "— nicht vorhanden —");

    private int? _id;
    private byte[]? _sample;

    public override string Title => _id is null ? (IsCopy ? "Importprofil kopieren" : "Neues Importprofil") : "Importprofil bearbeiten";

    /// <summary>Mitgelieferte Profile werden nicht verändert; der Editor speichert dann eine Kopie.</summary>
    public bool IsCopy { get; private set; }
    public override double DialogWidth => 680;

    public int? SavedId { get; private set; }

    public IReadOnlyList<Option<string>> Encodings { get; } =
    [
        new(CsvLayout.AutoEncoding, "Automatisch erkennen"),
        new("utf-8", "UTF-8"),
        new("windows-1252", "Windows-1252 (ANSI)"),
    ];

    public IReadOnlyList<Option<string>> Delimiters { get; } = [new(";", "Semikolon ;"), new(",", "Komma ,"), new("\t", "Tabulator"), new("|", "Senkrechter Strich |")];
    public IReadOnlyList<Option<string>> DecimalSeparators { get; } = [new(",", "Komma (1.234,56)"), new(".", "Punkt (1,234.56)")];
    public IReadOnlyList<string> DateFormats { get; } = ["dd.MM.yyyy", "dd.MM.yy", "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy"];

    public IReadOnlyList<Option<AmountMode>> AmountModes { get; } =
    [
        new(AmountMode.SingleSigned, "Eine Spalte mit Vorzeichen"),
        new(AmountMode.DebitCredit, "Getrennte Spalten Soll/Haben"),
    ];

    public ObservableCollection<ColumnOption> Columns { get; } = [];

    public ColumnMappingViewModel BookingDate { get; } = new("Buchungsdatum", true);
    public ColumnMappingViewModel ValueDate { get; } = new("Wertstellung", false);
    public ColumnMappingViewModel Counterparty { get; } = new("Empfänger/Auftraggeber", false);
    public ColumnMappingViewModel Purpose { get; } = new("Verwendungszweck", false);
    public ColumnMappingViewModel BookingText { get; } = new("Buchungstext", false);
    public ColumnMappingViewModel CounterpartyIban { get; } = new("IBAN Gegenseite", false);
    public ColumnMappingViewModel Amount { get; } = new("Betrag", true);
    public ColumnMappingViewModel Debit { get; } = new("Soll (Ausgang)", true);
    public ColumnMappingViewModel Credit { get; } = new("Haben (Eingang)", true);
    public ColumnMappingViewModel Balance { get; } = new("Saldo nach Buchung", false);
    public ColumnMappingViewModel Notes { get; } = new("Notiz", false);

    public IEnumerable<ColumnMappingViewModel> TextMappings => [BookingDate, ValueDate, Counterparty, Purpose, BookingText, Notes, CounterpartyIban, Balance];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial Option<string>? SelectedEncoding { get; set; }

    [ObservableProperty]
    public partial Option<string>? SelectedDelimiter { get; set; }

    [ObservableProperty]
    public partial string? HeaderMarker { get; set; }

    [ObservableProperty]
    public partial string SkipLinesText { get; set; } = "0";

    [ObservableProperty]
    public partial string DateFormat { get; set; } = "dd.MM.yyyy";

    [ObservableProperty]
    public partial Option<string>? SelectedDecimalSeparator { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDebitCredit))]
    public partial Option<AmountMode>? SelectedAmountMode { get; set; }

    [ObservableProperty]
    public partial bool InvertAmount { get; set; }

    [ObservableProperty]
    public partial string? IbanPreambleKey { get; set; }

    [ObservableProperty]
    public partial string? TestResult { get; set; }

    public bool IsDebitCredit => SelectedAmountMode?.Value == AmountMode.DebitCredit;
    public bool HasSample => _sample is not null;

    public void Initialize(ImportProfile? profile, byte[]? sample)
    {
        IsCopy = profile?.IsBuiltIn == true;
        _id = IsCopy ? null : profile?.Id;
        _sample = sample;
        var layout = profile is null ? new CsvLayout() : CsvLayout.FromProfile(profile);
        if (layout.HeaderNames is not null && sample is not null)
        {
            // Spaltennamen der Vorlage auf die Positionen dieser Datei übertragen; die Kopie arbeitet mit Positionen.
            layout = layout with { Columns = layout.ResolveColumns(profiles.ReadRaw(sample, layout).Header), HeaderNames = null };
        }

        Name = IsCopy ? $"{profile!.Name} (Kopie)" : profile?.Name ?? "";
        SelectedEncoding = Encodings.FirstOrDefault(e => e.Value == layout.Encoding) ?? Encodings[0];
        SelectedDelimiter = Delimiters.FirstOrDefault(d => d.Value == layout.Delimiter) ?? Delimiters[0];
        HeaderMarker = layout.HeaderMarker;
        SkipLinesText = layout.SkipLines.ToString();
        DateFormat = layout.DateFormat;
        SelectedDecimalSeparator = DecimalSeparators.FirstOrDefault(d => d.Value == layout.DecimalSeparator) ?? DecimalSeparators[0];
        SelectedAmountMode = AmountModes.First(m => m.Value == layout.AmountMode);
        InvertAmount = layout.InvertAmount;
        IbanPreambleKey = layout.IbanPreambleKey;

        ReloadColumns();
        ApplyColumns(layout.Columns);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(HasSample));
    }

    /// <summary>Liest die Kopfzeile mit den aktuellen Einstellungen (Zeichensatz, Trennzeichen, Kopfzeile) neu ein.</summary>
    [RelayCommand]
    private void RefreshColumns()
    {
        var current = BuildColumns();
        ReloadColumns();
        ApplyColumns(current);
    }

    [RelayCommand]
    private void Test()
    {
        if (_sample is null)
        {
            return;
        }
        try
        {
            var statement = profiles.TryParse(_sample, BuildLayout());
            if (!statement.HeaderFound)
            {
                TestResult = "Kopfzeile nicht gefunden – Kopfzeilen-Text oder übersprungene Zeilen prüfen.";
                return;
            }
            var valid = statement.Rows.Count(r => r.IsValid);
            var firstError = statement.Rows.FirstOrDefault(r => !r.IsValid);
            var firstValid = statement.Rows.FirstOrDefault(r => r.IsValid);
            TestResult = $"{valid} von {statement.Rows.Count} Zeilen gelesen."
                         + (firstValid is not null ? $"\nErste Zeile: {firstValid.BookingDate:dd.MM.yyyy} · {firstValid.Counterparty} · {MoneyFormat.Format(firstValid.Amount ?? 0)}" : "")
                         + (firstError is not null ? $"\nZeile {firstError.LineNumber}: {firstError.Error}" : "");
        }
        catch (Domain.Common.DomainException e)
        {
            TestResult = e.Message;
        }
    }

    protected override async Task SaveCoreAsync() => SavedId = await profiles.SaveAsync(_id, Name, BuildLayout());

    private CsvLayout BuildLayout() => new()
    {
        Encoding = SelectedEncoding?.Value ?? CsvLayout.AutoEncoding,
        Delimiter = SelectedDelimiter?.Value ?? ";",
        HeaderMarker = string.IsNullOrWhiteSpace(HeaderMarker) ? null : HeaderMarker.Trim(),
        SkipLines = int.TryParse(SkipLinesText, out var skip) && skip >= 0 ? skip : 0,
        DateFormat = string.IsNullOrWhiteSpace(DateFormat) ? "dd.MM.yyyy" : DateFormat.Trim(),
        DecimalSeparator = SelectedDecimalSeparator?.Value ?? ",",
        AmountMode = SelectedAmountMode?.Value ?? AmountMode.SingleSigned,
        InvertAmount = InvertAmount,
        IbanPreambleKey = string.IsNullOrWhiteSpace(IbanPreambleKey) ? null : IbanPreambleKey.Trim(),
        Columns = BuildColumns(),
    };

    private CsvColumns BuildColumns() => new()
    {
        BookingDate = BookingDate.Selected?.Index,
        ValueDate = ValueDate.Selected?.Index,
        Counterparty = Counterparty.Selected?.Index,
        Purpose = Purpose.Selected?.Index,
        BookingText = BookingText.Selected?.Index,
        CounterpartyIban = CounterpartyIban.Selected?.Index,
        Amount = Amount.Selected?.Index,
        Debit = Debit.Selected?.Index,
        Credit = Credit.Selected?.Index,
        Balance = Balance.Selected?.Index,
        Notes = Notes.Selected?.Index,
    };

    private void ReloadColumns()
    {
        IReadOnlyList<string> header = [];
        if (_sample is not null)
        {
            header = profiles.ReadRaw(_sample, BuildLayout() with { Columns = new CsvColumns() }).Header;
        }

        Columns.Clear();
        Columns.Add(NoColumn);
        var count = header.Count > 0 ? header.Count : FallbackColumnCount;
        for (var i = 0; i < count; i++)
        {
            var name = i < header.Count && header[i].Length > 0 ? header[i] : "";
            Columns.Add(new ColumnOption(i, name.Length > 0 ? $"{i + 1}: {name}" : $"Spalte {i + 1}"));
        }
    }

    private void ApplyColumns(CsvColumns columns)
    {
        ColumnOption Find(int? index) => Columns.FirstOrDefault(c => c.Index == index) ?? NoColumn;
        BookingDate.Selected = Find(columns.BookingDate);
        ValueDate.Selected = Find(columns.ValueDate);
        Counterparty.Selected = Find(columns.Counterparty);
        Purpose.Selected = Find(columns.Purpose);
        BookingText.Selected = Find(columns.BookingText);
        CounterpartyIban.Selected = Find(columns.CounterpartyIban);
        Amount.Selected = Find(columns.Amount);
        Debit.Selected = Find(columns.Debit);
        Credit.Selected = Find(columns.Credit);
        Balance.Selected = Find(columns.Balance);
        Notes.Selected = Find(columns.Notes);
    }
}
