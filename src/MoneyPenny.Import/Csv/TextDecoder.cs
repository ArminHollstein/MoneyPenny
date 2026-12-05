using System.Text;
using MoneyPenny.Application.Importing;

namespace MoneyPenny.Import.Csv;

/// <summary>
/// Dekodiert Dateiinhalte. "auto": BOM beachten (UTF-8, UTF-16), UTF-16 ohne BOM an den Nullbytes erkennen,
/// sonst UTF-8 versuchen und bei ungültigen Bytes auf Windows-1252 ausweichen – ältere Bankexporte (z. B. ING)
/// sind ANSI-kodiert, mit Excel als „Unicode-Text“ gespeicherte Dateien UTF-16.
/// </summary>
internal static class TextDecoder
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Ab diesem Anteil Nullbytes an geraden bzw. ungeraden Positionen gilt eine Datei ohne BOM als UTF-16.</summary>
    private const double Utf16NullShare = 0.3;

    static TextDecoder() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static (string Text, string EncodingName) Decode(byte[] content, string encoding)
    {
        if (!encoding.Equals(CsvLayout.AutoEncoding, StringComparison.OrdinalIgnoreCase))
        {
            var explicitEncoding = Encoding.GetEncoding(encoding);
            return (StripBom(explicitEncoding.GetString(content)), explicitEncoding.WebName);
        }

        if (DetectByBom(content) is { } withBom)
        {
            return (withBom.GetString(content, withBom.Preamble.Length, content.Length - withBom.Preamble.Length), withBom.WebName);
        }
        if (DetectUtf16WithoutBom(content) is { } utf16)
        {
            return (utf16.GetString(content), utf16.WebName);
        }
        try
        {
            return (StrictUtf8.GetString(content), "utf-8");
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.GetEncoding(1252).GetString(content), "windows-1252");
        }
    }

    private static Encoding? DetectByBom(ReadOnlySpan<byte> content) =>
        content.StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8
        : content.StartsWith(Encoding.Unicode.Preamble) ? Encoding.Unicode
        : content.StartsWith(Encoding.BigEndianUnicode.Preamble) ? Encoding.BigEndianUnicode
        : null;

    /// <summary>
    /// Text aus lateinischen Zeichen hat in UTF-16 bei fast jedem Zeichen ein Nullbyte – Little Endian an den
    /// ungeraden, Big Endian an den geraden Positionen. In UTF-8 oder ANSI kommen Nullbytes praktisch nicht vor.
    /// </summary>
    private static Encoding? DetectUtf16WithoutBom(byte[] content)
    {
        var sample = content.AsSpan(0, Math.Min(content.Length, 4096) & ~1);
        if (sample.Length < 4)
        {
            return null;
        }
        int evenNulls = 0, oddNulls = 0;
        for (var i = 0; i < sample.Length; i += 2)
        {
            evenNulls += sample[i] == 0 ? 1 : 0;
            oddNulls += sample[i + 1] == 0 ? 1 : 0;
        }
        var pairs = sample.Length / 2.0;
        return oddNulls / pairs >= Utf16NullShare && evenNulls < oddNulls ? Encoding.Unicode
            : evenNulls / pairs >= Utf16NullShare && oddNulls < evenNulls ? Encoding.BigEndianUnicode
            : null;
    }

    private static string StripBom(string text) => text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
}
