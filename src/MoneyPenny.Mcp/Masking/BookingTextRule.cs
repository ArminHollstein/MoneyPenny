namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Lastschrift (Basis-, Firmenlastschrift) und Kartenzahlung gibt es nur gegenüber Firmen: Privatpersonen können
/// weder SEPA-Lastschriften einziehen noch Kartenzahlungen annehmen.
/// </summary>
internal sealed class BookingTextRule : ICompanyRule
{
    private static readonly string[] Markers = ["lastschrift", "kartenzahlung"];

    public bool Matches(string counterparty, string? bookingText) =>
        bookingText is not null && Markers.Any(m => bookingText.Contains(m, StringComparison.OrdinalIgnoreCase));
}
