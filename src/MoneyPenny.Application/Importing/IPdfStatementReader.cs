namespace MoneyPenny.Application.Importing;

/// <summary>
/// Ein Konto aus einem PDF-Kontoauszug. Die Salden der Zeilen sind aus dem alten Saldo fortgeschrieben;
/// passt die Summe nicht zum neuen Saldo, enthält <see cref="Rows"/> eine Fehlerzeile.
/// </summary>
public sealed record PdfStatementAccount(string? Iban, IReadOnlyList<StatementRow> Rows);

/// <summary>Kontoauszug als PDF; Sparkonten-Auszüge enthalten mehrere Konten.</summary>
public sealed record PdfStatement(IReadOnlyList<PdfStatementAccount> Accounts);

public interface IPdfStatementReader
{
    /// <summary>Liest einen PDF-Kontoauszug; <c>null</c>, wenn das PDF kein bekannter Kontoauszug ist (z. B. ein Depot-Beleg).</summary>
    PdfStatement? Read(byte[] content);
}

public static class StatementFile
{
    public static bool IsPdf(ReadOnlySpan<byte> content) => content.StartsWith("%PDF"u8);
}
