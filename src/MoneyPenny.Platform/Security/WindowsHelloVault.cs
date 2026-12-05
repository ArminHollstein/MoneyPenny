using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.Security.Credentials;

namespace MoneyPenny.Platform.Security;

public enum HelloUnlockStatus
{
    Success,

    /// <summary>Der Nutzer hat den Hello-Dialog abgebrochen oder lieber das Passwort gewählt.</summary>
    Cancelled,

    /// <summary>Hello ist gerade nicht nutzbar (z. B. kein Fingerleser angeschlossen) – Passwort verwenden.</summary>
    Unavailable,

    /// <summary>Der Hello-Schlüssel existiert nicht mehr (Hello in Windows zurückgesetzt) – neu einrichten.</summary>
    KeyMissing,
}

public sealed record HelloUnlockResult(HelloUnlockStatus Status, string? Password = null);

/// <summary>
/// Hinterlegt das Datenbank-Passwort für die Entsperrung mit Windows Hello. Das Passwort liegt AES-GCM-verschlüsselt im
/// Benutzerprofil; der Schlüssel entsteht erst aus der Signatur eines festen Zufallswerts mit dem Hello-Schlüssel (RSA,
/// im TPM, freigegeben nur nach PIN/Fingerabdruck/Gesicht). Die RSA-Signatur (PKCS#1 v1.5) ist deterministisch, daher
/// ergibt jede Freigabe denselben Schlüssel – ohne Hello-Bestätigung lässt sich das Passwort nicht entschlüsseln.
/// Je Datenbankdatei gibt es einen eigenen Schlüssel.
/// </summary>
public sealed class WindowsHelloVault : IHelloVault
{
    private static readonly byte[] KeyInfo = "MoneyPenny Windows Hello"u8.ToArray();
    private readonly string _keyName;
    private readonly string _vaultPath;

    /// <param name="databasePath">Datenbankdatei, für die der Schlüssel gilt.</param>
    /// <param name="dataFolder">Ordner für die Datei mit dem verschlüsselten Passwort.</param>
    public WindowsHelloVault(string databasePath, string dataFolder)
    {
        var id = DatabaseId(databasePath);
        _keyName = $"MoneyPenny-{id}";
        _vaultPath = Path.Combine(dataFolder, $"hello-{id}.json");
    }

    /// <summary>
    /// Kennung je Datenbankdatei für Schlüsselname und Ablagedatei. Darf sich nie ändern, sonst findet weder App noch
    /// MCP-Server eine bestehende Hello-Einrichtung wieder.
    /// </summary>
    internal static string DatabaseId(string databasePath) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(databasePath).ToUpperInvariant())))[..16];

    internal string KeyName => _keyName;

    internal string VaultPath => _vaultPath;

    public bool IsEnabled => File.Exists(_vaultPath);

    /// <summary>Ist auf diesem PC Windows Hello (PIN, Fingerabdruck oder Gesicht) eingerichtet?</summary>
    public static async Task<bool> IsSupportedAsync()
    {
        try
        {
            return await KeyCredentialManager.IsSupportedAsync();
        }
        catch (Exception)
        {
            // Ältere Windows-Versionen oder deaktivierte Richtlinie.
            return false;
        }
    }

    Task<bool> IHelloVault.IsHelloSupportedAsync() => IsSupportedAsync();

    /// <summary>Legt den Hello-Schlüssel an (mit Hello-Dialog) und hinterlegt das Passwort; <c>false</c> bei Abbruch.</summary>
    public async Task<bool> EnableAsync(string password)
    {
        var created = await KeyCredentialManager.RequestCreateAsync(_keyName, KeyCredentialCreationOption.ReplaceExisting);
        if (created.Status != KeyCredentialStatus.Success)
        {
            return false;
        }

        var challenge = RandomNumberGenerator.GetBytes(32);
        if (await DeriveKeyAsync(created.Credential, challenge) is not { } key)
        {
            return false;
        }
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var plain = Encoding.UTF8.GetBytes(password);
        var cipher = new byte[plain.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        using (var aes = new AesGcm(key, tag.Length))
        {
            aes.Encrypt(nonce, plain, cipher, tag);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_vaultPath)!);
        await File.WriteAllTextAsync(_vaultPath, JsonSerializer.Serialize(new VaultFile(challenge, nonce, cipher, tag)));
        return true;
    }

    /// <summary>Zeigt den Hello-Dialog und liefert nach Bestätigung das hinterlegte Passwort.</summary>
    public async Task<HelloUnlockResult> UnlockAsync()
    {
        if (!IsEnabled || ReadVault() is not { } vault)
        {
            return new HelloUnlockResult(HelloUnlockStatus.KeyMissing);
        }

        var opened = await KeyCredentialManager.OpenAsync(_keyName);
        if (opened.Status == KeyCredentialStatus.NotFound)
        {
            return new HelloUnlockResult(HelloUnlockStatus.KeyMissing);
        }
        if (opened.Status != KeyCredentialStatus.Success)
        {
            return new HelloUnlockResult(HelloUnlockStatus.Unavailable);
        }

        var signed = await opened.Credential.RequestSignAsync(vault.Challenge.AsBuffer());
        switch (signed.Status)
        {
            case KeyCredentialStatus.UserCanceled or KeyCredentialStatus.UserPrefersPassword:
                return new HelloUnlockResult(HelloUnlockStatus.Cancelled);
            case not KeyCredentialStatus.Success:
                return new HelloUnlockResult(HelloUnlockStatus.Unavailable);
        }

        var key = Derive(signed.Result.ToArray(), vault.Challenge);
        var plain = new byte[vault.Cipher.Length];
        try
        {
            using var aes = new AesGcm(key, vault.Tag.Length);
            aes.Decrypt(vault.Nonce, vault.Cipher, vault.Tag, plain);
        }
        catch (CryptographicException)
        {
            // Hello-Schlüssel wurde ersetzt – das hinterlegte Passwort ist nicht mehr lesbar.
            return new HelloUnlockResult(HelloUnlockStatus.KeyMissing);
        }
        return new HelloUnlockResult(HelloUnlockStatus.Success, Encoding.UTF8.GetString(plain));
    }

    /// <summary>Entfernt das hinterlegte Passwort und den Hello-Schlüssel.</summary>
    public async Task DisableAsync()
    {
        if (File.Exists(_vaultPath))
        {
            File.Delete(_vaultPath);
        }
        try
        {
            await KeyCredentialManager.DeleteAsync(_keyName);
        }
        catch (Exception)
        {
            // Schlüssel existiert nicht (mehr) – nichts zu tun.
        }
    }

    private static async Task<byte[]?> DeriveKeyAsync(KeyCredential credential, byte[] challenge)
    {
        var signed = await credential.RequestSignAsync(challenge.AsBuffer());
        return signed.Status == KeyCredentialStatus.Success ? Derive(signed.Result.ToArray(), challenge) : null;
    }

    private static byte[] Derive(byte[] signature, byte[] challenge) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, signature, 32, salt: challenge, info: KeyInfo);

    private VaultFile? ReadVault()
    {
        try
        {
            return JsonSerializer.Deserialize<VaultFile>(File.ReadAllText(_vaultPath));
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }
    }

    private sealed record VaultFile(byte[] Challenge, byte[] Nonce, byte[] Cipher, byte[] Tag);
}
