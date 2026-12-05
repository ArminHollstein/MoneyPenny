using System.Text.RegularExpressions;

namespace MoneyPenny.Mcp.Masking;

/// <summary>Rechtsform oder typisches Firmenwort im Namen („Stadtwerke Musterstadt GmbH“, „Kreissparkasse Musterstadt“).</summary>
internal sealed partial class LegalFormRule : ICompanyRule
{
    /// <summary>Muss als ganzes Wort dastehen: „AG“ in „Musterbau AG“, nicht in „Agnes“.</summary>
    private static readonly HashSet<string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmbh", "mbh", "ag", "se", "kg", "kgaa", "ohg", "ug", "eg", "ltd", "inc", "llc", "plc",
        "e.v", "e.k", "e.kfm", "b.v", "s.a", "n.v", "stiftung", "holding",
    };

    /// <summary>Wortende genügt, auch das ganze Wort: „Kreissparkasse“, „Sparkasse Musterstadt“.</summary>
    private static readonly string[] Endings = ["sparkasse", "versicherung", "versicherungen", "krankenkasse"];

    /// <summary>
    /// Nur in Zusammensetzungen („Postbank“, „Volksbank“), nicht das einzelne Wort „Bank“: Das wäre auch ein Nachname und
    /// würde dann einen Personennamen preisgeben. „Deutsche Bank“ erkennt stattdessen die Lastschrift.
    /// </summary>
    private static readonly string[] CompoundEndings = ["bank"];

    /// <summary>Wortanfang genügt: „Stadtwerke Musterstadt“, „Finanzamt Musterstadt“, „Bankhaus Beispiel“.</summary>
    private static readonly string[] Beginnings = ["stadtwerke", "finanzamt", "bankhaus"];

    public bool Matches(string counterparty, string? bookingText) =>
        Tokens(counterparty).Any(IsCompanyWord);

    private static bool IsCompanyWord(string token) =>
        Words.Contains(token)
        || Endings.Any(e => token.EndsWith(e, StringComparison.OrdinalIgnoreCase))
        || CompoundEndings.Any(e => token.Length > e.Length && token.EndsWith(e, StringComparison.OrdinalIgnoreCase))
        || Beginnings.Any(b => token.StartsWith(b, StringComparison.OrdinalIgnoreCase));

    /// <summary>Wörter ohne Satzzeichen außer dem Punkt in Abkürzungen; ein Schlusspunkt gehört nicht dazu („GmbH.“).</summary>
    private static IEnumerable<string> Tokens(string text) =>
        TokenPattern().Matches(text).Select(m => m.Value.TrimEnd('.')).Where(t => t.Length > 0);

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:\.[\p{L}\p{N}]+)*\.?")]
    private static partial Regex TokenPattern();
}
