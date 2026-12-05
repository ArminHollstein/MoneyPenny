using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Importing;

public enum AmountMode
{
    /// <summary>Ein Betragsfeld mit Vorzeichen.</summary>
    SingleSigned,

    /// <summary>Getrennte Spalten für Soll und Haben.</summary>
    DebitCredit,
}

/// <summary>Beschreibt, wie eine CSV-Datei einer Bank gelesen wird.</summary>
public class ImportProfile : Entity
{
    public string Name { get; set; } = "";
    public string Encoding { get; set; } = "utf-8";
    public string Delimiter { get; set; } = ";";
    public int SkipLines { get; set; }
    public string DateFormat { get; set; } = "dd.MM.yyyy";
    public string DecimalSeparator { get; set; } = ",";
    public AmountMode AmountMode { get; set; }

    /// <summary>Spaltenzuordnung als JSON (Zielfeld → Spaltenname/-index).</summary>
    public string ColumnMapping { get; set; } = "{}";
    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// Vom Nutzer bestätigte Spaltenzuordnungen je Kopfzeile (JSON). Wird beim Aktualisieren
    /// mitgelieferter Profile nicht überschrieben.
    /// </summary>
    public string ConfirmedMappings { get; set; } = "[]";
}

public class ImportBatch : Entity
{
    public int AccountId { get; set; }
    public int? ImportProfileId { get; set; }
    public string FileName { get; set; } = "";
    public DateTime ImportedAt { get; set; }
    public int RowCount { get; set; }

    /// <summary>Anfangssaldo und -datum des Kontos vor diesem Import, falls der Import sie geändert hat (für "Rückgängig").</summary>
    public decimal? PreviousOpeningBalance { get; set; }
    public DateOnly? PreviousOpeningDate { get; set; }

    public bool ChangedOpening => PreviousOpeningDate is not null;

    /// <summary>Übernimmt einen neuen Anfang für das Konto und merkt sich den bisherigen.</summary>
    public void ApplyOpening(Banking.Account account, DatedBalance opening)
    {
        PreviousOpeningBalance = account.OpeningBalance;
        PreviousOpeningDate = account.OpeningDate;
        account.OpeningBalance = opening.Balance;
        account.OpeningDate = opening.Date;
    }

    /// <summary>Stellt den Anfang des Kontos vor diesem Import wieder her.</summary>
    public void RestoreOpening(Banking.Account account)
    {
        if (PreviousOpeningDate is { } date)
        {
            account.OpeningDate = date;
            account.OpeningBalance = PreviousOpeningBalance ?? 0;
        }
    }
}
