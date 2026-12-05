using System.Text.RegularExpressions;

namespace MoneyPenny.Application.Importing;

/// <summary>
/// Liest IBAN-Kandidaten aus Dateinamen wie <c>20260725_Umsatzanzeige_DE89370400440532013000.csv</c> (ING).
/// Kandidaten werden nur gegen die IBANs der eigenen Konten abgeglichen, nicht als gültig vorausgesetzt.
/// </summary>
public static partial class StatementFileName
{
    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z]{2}\d{2}[A-Z0-9]{11,30}(?![A-Z0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex IbanCandidate();

    public static IReadOnlyList<string> IbanCandidates(string? fileName) =>
        string.IsNullOrEmpty(fileName)
            ? []
            : IbanCandidate().Matches(Path.GetFileNameWithoutExtension(fileName)).Select(m => m.Value.ToUpperInvariant()).ToList();
}
