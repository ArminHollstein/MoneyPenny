# Mitmachen

Danke für dein Interesse an MoneyPenny! Das Projekt wird privat entwickelt. Fehlermeldungen und Ideen sind sehr
willkommen, Code-Beiträge bitte vorher absprechen.

## Fehler und Wünsche

- **Fehler** und **Wünsche** über [Issues](../../issues/new/choose) melden; die Vorlagen fragen ab, was ich brauche.
- Vorher kurz suchen, ob es das Thema schon gibt.
- **Sicherheitslücken nie als Issue**, sondern vertraulich melden – siehe [SECURITY.md](SECURITY.md).

## Keine echten Daten

Issues, Screenshots und Anhänge sind öffentlich. Bitte **keine echten Kontoauszüge, Kassenbons, IBANs, Namen oder
Beträge** hochladen. Wenn ein Import nicht klappt, genügt meist der Aufbau der Datei: Spaltenüberschriften, eine
erfundene Beispielzeile, Trennzeichen und Zeichensatz. Screenshots am besten mit der Beispiel-Datenbank machen
(siehe [README](README.md#entwicklung)).

## Code beitragen

1. Erst ein Issue anlegen und den Vorschlag beschreiben, damit wir klären, ob und wie er passt.
2. Danach einen Pull Request auf `main` öffnen – klein und auf ein Thema beschränkt.

Bauen und testen (Befehle in der [README](README.md#entwicklung)):

| Schritt | Befehl |
|---|---|
| Bauen | `dotnet build` |
| Tests | `dotnet test` |
| App starten (Beispieldaten) | `dotnet run --project build/SampleData`, dann die App mit `--db artifacts\sample\beispiel.db` |

Hinweise zum Code:

- Oberfläche und Bedienungsanleitung sind **deutsch**; neue Funktionen in [docs/Bedienungsanleitung.md](docs/Bedienungsanleitung.md)
  beschreiben.
- Schichten: Logik in `MoneyPenny.Domain`, Fachlogik als Services in `MoneyPenny.Application`, Datenbank in
  `MoneyPenny.Data`, Oberfläche (WPF, MVVM mit CommunityToolkit.Mvvm) in `MoneyPenny.App`.
- Neue Logik mit xUnit-Tests absichern; Testdaten sind immer erfunden.
- Zeilenenden und Formatierung der jeweiligen Datei beibehalten.

Mit einem Beitrag stimmst du zu, dass er unter der [MIT-Lizenz](LICENSE) des Projekts veröffentlicht wird. Es gilt der
[Verhaltenskodex](CODE_OF_CONDUCT.md).
