using MoneyPenny.Platform.Security;

namespace MoneyPenny.App.Tests;

public sealed class WindowsHelloVaultTests
{
    /// <summary>
    /// Die Kennung bestimmt Schlüsselname und Ablagedatei. Ändert sie sich, findet niemand eine bestehende
    /// Hello-Einrichtung wieder – der erwartete Wert ist deshalb fest (SHA-256 von <c>C:\DATEN\TEST.DB</c>, 16 Hex-Zeichen).
    /// </summary>
    [Fact]
    public void Kennung_der_Datenbank_bleibt_stabil()
    {
        Assert.Equal("1972C8C065FB169A", WindowsHelloVault.DatabaseId(@"C:\Daten\test.db"));
    }

    [Fact]
    public void Kennung_ignoriert_Gross_und_Kleinschreibung_des_Pfads()
    {
        Assert.Equal(WindowsHelloVault.DatabaseId(@"C:\Daten\test.db"), WindowsHelloVault.DatabaseId(@"c:\DATEN\TEST.db"));
    }

    [Fact]
    public void Schluesselname_und_Datei_werden_aus_der_Kennung_abgeleitet()
    {
        var vault = new WindowsHelloVault(@"C:\Daten\test.db", @"C:\Ablage");

        Assert.Equal("MoneyPenny-1972C8C065FB169A", vault.KeyName);
        Assert.Equal(@"C:\Ablage\hello-1972C8C065FB169A.json", vault.VaultPath);
    }
}
