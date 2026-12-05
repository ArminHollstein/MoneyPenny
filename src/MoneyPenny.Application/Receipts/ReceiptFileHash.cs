using System.Security.Cryptography;

namespace MoneyPenny.Application.Receipts;

/// <summary>Kennung einer Bon-Datei nach ihrem Inhalt – gleich, wie sie heißt oder wohin sie kopiert wurde.</summary>
public static class ReceiptFileHash
{
    public static string Of(byte[] content) => Convert.ToHexString(SHA256.HashData(content));
}
