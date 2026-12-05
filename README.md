<p align="center">
  <img src="src/MoneyPenny.App/Assets/MoneyPenny.png" width="120" alt="MoneyPenny-Logo">
</p>

<h1 align="center">MoneyPenny</h1>

<p align="center">Private Finanzverwaltung für Windows – lokal und verschlüsselt.</p>

<p align="center">
  <img src="docs/images/uebersicht.png" width="820" alt="Die Übersicht von MoneyPenny mit Beispieldaten">
</p>

Konten, Buchungen und Depots an einem Ort: Kontoauszüge importieren (CSV, ING-PDF), Ausgaben automatisch kategorisieren,
Kassenbons erfassen und auswerten, wohin das Geld fließt. Alle Daten bleiben verschlüsselt auf dem eigenen Rechner – es gibt
keine Cloud und kein Konto.

## Installieren

1. Unter **[Releases](../../releases)** die neueste `MoneyPenny-<Version>-Setup.exe` herunterladen und starten – keine
   Administratorrechte nötig.
2. Windows SmartScreen warnt, weil das Programm nicht signiert ist: **Weitere Informationen › Trotzdem ausführen**.
3. Beim ersten Start ein Passwort festlegen. **Ohne Passwort und ohne Sicherung sind die Daten nicht wiederherstellbar.**

Hilfe: in der App **F1** oder die [Bedienungsanleitung](docs/Bedienungsanleitung.md).

Voraussetzung: Windows 10/11 (64 Bit). Der Import kennt die Kontoauszüge der ING; für andere Banken lassen sich
CSV-Profile anlegen. Privat entwickelt, ohne Gewähr – Lizenz: [MIT](LICENSE).

## Hinweise und Haftung

- **Keine Beratung:** MoneyPenny ersetzt keine Steuer-, Anlage- oder Finanzberatung. Berechnungen, Auswertungen,
  Prognosen und Kurse können unvollständig oder falsch sein – wichtige Werte, etwa für die Steuererklärung, anhand der
  Originalbelege prüfen.
- **Kurse:** Kurse kommen von einer öffentlichen Quelle (Lang & Schwarz) und können verzögert sein oder fehlen.
- **Deine Daten:** Alles liegt verschlüsselt nur auf deinem Rechner. Ohne Passwort und ohne Sicherung sind die Daten nicht
  wiederherstellbar – regelmäßig ein Backup anlegen (Einstellungen › Backup speichern).
- **Gewährleistung und Haftung:** Die Software wird kostenlos und „wie besehen“ zur Verfügung gestellt, ohne Gewährleistung
  (siehe [LICENSE](LICENSE)). Die Haftung richtet sich nach den gesetzlichen Vorschriften; bei unentgeltlicher Überlassung
  ist sie auf Vorsatz und grobe Fahrlässigkeit beschränkt.
- **Marken:** MoneyPenny ist ein privates Projekt ohne Verbindung zur ING oder zu Lang & Schwarz; die Namen dienen nur
  der Beschreibung unterstützter Formate und Quellen.
- **Software Dritter:** Die verwendeten Bibliotheken und ihre Lizenzen stehen in `THIRD-PARTY-NOTICES.txt` neben der
  `MoneyPenny.exe` (in Zip und Installer enthalten; erzeugt von `build\make-third-party-notices.ps1`).

## Entwicklung

| Aufgabe | Befehl |
|---|---|
| Bauen | `dotnet build` |
| Tests | `dotnet test` |
| Neue Migration | `dotnet ef migrations add <Name> --project src/MoneyPenny.Data --output-dir Persistence/Migrations` |
| App-Icon neu erzeugen | `dotnet run build/branding/generate-icon.cs` (schreibt `src/MoneyPenny.App/Assets/MoneyPenny.ico` und `.png`) |
| Beispiel-Datenbank erzeugen | `dotnet run --project build/SampleData` (erfundene Daten, 3 Jahre bis heute: Konten inkl. Sparbrief und Festgeld, Depot mit Edelmetallen, Kassenbons mit Bild, Vormerkungen, Importe; schreibt `artifacts/sample/beispiel.db`, Passwort `test`) |
| Beispiel-Datenbank öffnen (Debug) | `$env:MONEYPENNY_DEV_PASSWORD='test'; dotnet run --project src/MoneyPenny.App -- --db artifacts\sample\beispiel.db` (ohne die Variable fragt die App nach dem Passwort) |
| Bedienungsanleitung als PDF | `.\build\make-manual-pdf.ps1 [-OutputPath <Datei>]` (Pandoc und Edge nötig; Standard: `artifacts\demo\Bedienungsanleitung.pdf`) |
| Screenshots der Anleitung | `.\build\make-screenshots.ps1` (Beispiel-Datenbank, Debug-Build; schreibt `docs\images`, Fenster dabei nicht bedienen) |
| Vorschaubild für GitHub | `msedge --headless=new --hide-scrollbars --window-size=1280,640 --screenshot=<Pfad>\docs\images\social-preview.png build\branding\social-preview.html` (danach unter Settings › General › Social preview hochladen) |
| Lizenzhinweise erzeugen | `.\build\make-third-party-notices.ps1 -OutputPath <Datei>` (alle Bibliotheken der Exe mit Lizenz, Copyright und den Hinweisen der Pakete; `publish.ps1` legt die Datei neben die Exe – bricht ab, wenn ein Paket keine erkennbare Lizenz hat, dann in `$LicenseOverrides` eintragen) |
| Vorführpaket (Exe + Beispiel-DB + Startskript) | `.\build\make-demo-stick.ps1 [-Destination J:\Ulli\MoneyPenny] [-Open]` (baut `artifacts\demo\` samt Bedienungsanleitung als PDF und nennt am Ende den Ergebnispfad, `-Open` zeigt ihn im Explorer; Start per `Start-Demo.cmd`, Passwort `test`) |

Startparameter der App:

| Parameter | Wirkung |
|---|---|
| `--db <Pfad>` | andere Datenbankdatei verwenden (z. B. Testdaten) |
| `--page <Seite>` | auf einer Seite starten (`dashboard`, `konten`, `buchungen`, `import`, `kategorien`, `regeln`, `einstellungen`) |
| `<Datei>.csv` | direkt die Importvorschau für diese Datei öffnen |

Nur in Debug-Builds: Die Umgebungsvariable `MONEYPENNY_DEV_PASSWORD` entsperrt die Datenbank ohne Login-Dialog (für automatisierte Oberflächentests).

## MCP-Server (Claude)

`MoneyPenny.Mcp` ist ein lokaler MCP-Server (stdio, kein Netzwerk-Port), mit dem Claude Fragen zu den eigenen Finanzen
beantworten kann. Er liest dieselben Daten wie die App, aber nur lesend. **Was Claude zurückbekommt, geht an die Cloud von
Anthropic** – deshalb maskiert der Server Gegenseiten, IBANs und lange Nummern (Einzelheiten und Grenzen in der
[Bedienungsanleitung, Kapitel 16](docs/Bedienungsanleitung.md#16-mit-claude-arbeiten-mcp-server)).

| Aufgabe | Befehl |
|---|---|
| Veröffentlichen | `dotnet publish src/MoneyPenny.Mcp -c Release -o "$env:LOCALAPPDATA\MoneyPenny\mcp"` (framework-abhängig, .NET 10 nötig) |
| In Claude Code eintragen | `claude mcp add moneypenny -- "$env:LOCALAPPDATA\MoneyPenny\mcp\MoneyPenny.Mcp.exe"` (optional `--db <Pfad>` anhängen) |
| Austragen | `claude mcp remove moneypenny` |
| Protokoll | `%LOCALAPPDATA%\MoneyPenny\logs\mcp-<Datum>.log` (keine Passwörter, keine Buchungsinhalte) |

Voraussetzung: In der App ist unter *Einstellungen → Sicherheit* **Windows Hello** eingerichtet. Der Server entsperrt die
Datenbank beim ersten Werkzeugaufruf einer Sitzung per Hello; ein Passwort wird nirgends abgefragt oder gespeichert.

Beim Entwickeln gilt:

- Den Server **aus dem veröffentlichten Ordner** eintragen, nicht aus `src\MoneyPenny.Mcp\bin\Debug`. Eine laufende
  Claude-Sitzung hält die Dateien sonst fest, und `dotnet build` scheitert mit MSB3021/MSB3027.
- Nach Änderungen am Server den Ordner mit demselben `dotnet publish` neu schreiben, solange keine Sitzung ihn nutzt.
- Eine Datenbank aus einer **neueren** App-Version öffnet der Server nicht (dann den Server neu veröffentlichen), eine
  **ältere** ebenfalls nicht (dann die App einmal starten, damit sie migriert).
- Die Datenbank läuft im WAL-Modus. Der Server öffnet sie schreibgeschützt, SQLite darf aber die Hilfsdateien `-wal`
  und `-shm` anlegen.

## Release

1. Version in `Directory.Build.props` erhöhen.
2. `.\build\publish.ps1` ausführen (Tests → Veröffentlichen → Zip → Installer).

Ergebnis unter `artifacts\`:

| Datei | Inhalt |
|---|---|
| `publish\win-x64\MoneyPenny.exe` | eigenständige Exe, kein installiertes .NET nötig |
| `MoneyPenny-<Version>-win-x64.zip` | portable Version |
| `publish\win-x64\Bedienungsanleitung.pdf` | Bedienungsanleitung neben der Exe, auch in Zip und Installer (Startmenü-Eintrag, **F1**/Hilfe in der App) – nur mit Pandoc und Edge/Chrome (`build\make-manual-pdf.ps1`), sonst übersprungen |
| `MoneyPenny-<Version>-Setup.exe` | Installer ohne Adminrechte, mit Startmenü-Eintrag und „Öffnen mit“ für CSV – nur wenn Inno Setup 6 installiert ist (`winget install JRSoftware.InnoSetup`) |

## Daten

Die verschlüsselte Datenbank liegt unter `%LOCALAPPDATA%\MoneyPenny\moneypenny.db`, getrennt vom Programmordner.
Updates und Deinstallation lassen sie unangetastet. Backups über *Einstellungen → Backup speichern*.
