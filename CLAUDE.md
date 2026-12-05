# MoneyPenny – Hinweise für Claude

Private Finanzverwaltung (Windows), alle Daten lokal und verschlüsselt. Oberfläche deutsch. Befehle für Build, Tests,
Migrationen und Release stehen in der `README.md`.

## Technik

| Bereich | Wahl |
|---|---|
| Plattform | C# / .NET 10, WPF + WPF-UI 4.3.0 |
| MVVM | CommunityToolkit.Mvvm (`[ObservableProperty]` als `partial` Property, `[RelayCommand]`) |
| Daten | EF Core SQLite, verschlüsselt mit SQLite3MC |
| Diagramme | LiveCharts2 2.0.5 (Tooltip: `YToolTipLabelFormatter`, nicht `ToolTipLabelFormatter`) |
| Tests | xUnit |

## Schichten

| Projekt | Inhalt |
|---|---|
| `MoneyPenny.Domain` | Entitäten und reine Logik (z. B. `RecurringDetector`, `PriceSeries`, `TransferFinder`, `CategoryColors`) |
| `MoneyPenny.Application` | Services je Fachbereich, `IUnitOfWorkFactory`, Repositories als Interfaces, View-Modelle der Daten (`…View`, `…Draft`) |
| `MoneyPenny.Data` | EF Core, Repositories, `DatabaseSession`, Backup/Restore, `SafetyCopies` |
| `MoneyPenny.Import` | CSV-Profile, PDF-Belege und -Kontoauszüge der ING, Kursquelle Lang & Schwarz |
| `MoneyPenny.App` | WPF: Pages, ViewModels, Infrastructure |
| `MoneyPenny.Platform` | Windows-spezifisch und von App und MCP-Server geteilt: `WindowsHelloVault` (`IHelloVault`), `AppPaths`, `FileLoggerProvider` |
| `MoneyPenny.Mcp` | Lokaler MCP-Server (stdio, nur lesend): Tools in `Tools/`, Maskierung in `Masking/`, `DatabaseAccess` (Hello beim ersten Aufruf) |

Der MCP-Server gibt **nie Rohdaten** an Claude: Tools liefern nur `MaskedTransaction` bzw. eigene Übersichtstypen, die
Maskierung (`TransactionMasker`) ist die einzige Stelle, die über Gegenseiten, IBANs und Verwendungszwecke entscheidet.
Fehlermeldungen (`McpException`) gehen an das Modell und dürfen keine Pfade, Passwörter oder Namen enthalten. Der Server
läuft aus einem veröffentlichten Ordner (siehe `README.md`), nie aus `bin\Debug`; eine laufende Claude-Sitzung sperrt
sonst den Build (MSB3027).

Muster in der App, die wiederverwendet werden sollen:

- **Seiten:** `PageViewModel` mit `LoadAsync` und `RunAsync` (zeigt `DomainException` als Fehlermeldung).
- **Dialoge:** über `EditorLauncher` (Factory) → `EditorViewModel` + `EditorWindow`, Templates in `Resources/EditorTemplates.xaml`.
- **Navigation mit Vorbelegung:** `AppNavigator` (z. B. `ShowCategoryTransactions`, `ShowTransactionIdsAsync`).
- **Meldungen:** `DialogService.ShowSuccess/ShowInfo/...`, landen im `MessageLog` (Glocke). Betreffen sie Buchungen,
  eine `MessageAction` „Anzeigen“ mitgeben (`AppNavigator.ShowTransactionsAction`).
- **Diagramme:** `Charts` (Factory) und `ChartTheme`/`ChartColors` in `Infrastructure/Charts.cs`.
- **Kategoriefarben:** immer `CategoryHierarchy.ColorOf` (Unterkategorien erben abgestuft).

## Arbeitsweise in diesem Repo

- **Zeilenenden sind gemischt** (CRLF und LF je Datei). Stil der Datei erhalten. `sed -i` in Git Bash macht aus CRLF
  still LF – nicht für Edits verwenden. Edit-Tool oder ein Python-Helfer, der BOM und CRLF erhält. Nach Änderungen je
  Datei die Anzahl `\r` mit `git show HEAD:<datei>` vergleichen.
- **Python in Bash-Heredocs:** `\n` in Python-Strings kann zum echten Zeilenumbruch werden; deutsche
  Anführungszeichen „…“ brechen manchmal das Quoting. Längere Skripte lieber als Datei schreiben und ausführen.
- **XAML-Ressourcen:** Jeder `StaticResource`-Key muss in `Resources/Styles.xaml`, `App.xaml`,
  `Resources/EditorTemplates.xaml` oder lokal in der Datei definiert sein – sonst Absturz erst zur Laufzeit.
  `DefaultDatePickerStyle` kommt aus WPF-UI.
- **WPF-UI-Symbole** vor Verwendung prüfen: Name als Bytes in
  `~/.nuget/packages/wpf-ui/4.3.0/lib/net10.0-windows7.0/Wpf.Ui.dll` suchen.
- **Tests:** Ausgabe ist deutsch. Prüfen mit
  `dotnet test -nologo 2>&1 | grep -E "fehlgeschlagen|erfolgreich:|fehlerhaft "` – „fehlgeschlagen: 0“ muss dastehen.
  Die App selbst separat bauen (`dotnet build src/MoneyPenny.App`), sie hängt an keinem Testprojekt.
- **Migrationen:** nach `dotnet ef migrations add …` die erzeugte `design-time.db` löschen. `ModifiedAt` von Buchungen
  setzt `MoneyPennyDbContext.SaveChanges(Async)` zentral.
- **Gesperrte Build-Ausgabe** (MSB3021/MSB3027): läuft meist die App. Prozessname und PID melden, nichts beenden.

## Daten und Datenschutz

- `Assets/` enthält echte, nicht vollständig geschwärzte Belege und Kontoauszüge. Per `.gitignore` ausgeschlossen –
  **nie committen**, keine Werte daraus in Code oder Tests übernehmen. Tests verwenden erfundene Werte
  (gültige ISINs, z. B. `IE00B4L5Y983`, `DE0007164600`).
- Aus echten Dateien nur Aufbau, Muster, Zähler und Summen ausgeben – keine Namen, IBANs oder Verwendungszwecke.
- Datenbank des Nutzers: `%LOCALAPPDATA%\MoneyPenny\moneypenny.db`. Automatische Sicherungen daneben als
  `MoneyPenny-Backup-<Datum>_<Uhrzeit>-vor-Update|vor-Wiederherstellung.mpbak`.

## Pläne

Größere Vorhaben als Plan unter `docs/plans/` anlegen (der Ordner entsteht mit dem ersten Plan). Vor dem Umsetzen den Plan
lesen, offene Fragen klären, dann Schritt für Schritt (je Schritt ein Commit-Vorschlag).
