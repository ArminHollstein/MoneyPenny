# Sicherheit

MoneyPenny verwaltet Finanzdaten. Hinweise auf Sicherheitslücken nehme ich deshalb ernst und bin für jede Meldung dankbar.

## Lücke melden

Bitte **kein öffentliches Issue** anlegen, sondern die Lücke vertraulich melden:

1. Im Repository auf **Security › Report a vulnerability** gehen
   ([direkt zum Formular](../../security/advisories/new)).
2. Beschreiben, was betroffen ist, wie es sich nachvollziehen lässt und welche Version du verwendest
   (unten in den **Einstellungen**).

Bitte **keine echten Kontoauszüge, Belege, Datenbanken oder Passwörter** anhängen. Eine Beispiel-Datenbank mit
erfundenen Daten lässt sich erzeugen (siehe [README](README.md#entwicklung)).

MoneyPenny ist ein privat entwickeltes Projekt. Ich melde mich so bald wie möglich, kann aber keine festen Fristen zusagen.
Ist die Lücke behoben, veröffentliche ich einen Hinweis und nenne dich auf Wunsch.

## Unterstützte Versionen

Sicherheitskorrekturen gibt es nur für die **neueste Version** unter [Releases](../../releases).

## Worum es geht

| Bereich | Umsetzung |
|---|---|
| Datenhaltung | nur lokal unter `%LOCALAPPDATA%\MoneyPenny`, keine Cloud, kein Konto |
| Verschlüsselung | SQLite-Datenbank, verschlüsselt mit SQLite3MC; Schlüssel aus dem Passwort |
| Anmeldung | Passwort oder Windows Hello; automatische Sperre nach Leerlauf und beim Sperren von Windows |
| Sicherungen | `.mpbak`-Dateien, ebenfalls verschlüsselt |
| Netzwerk | nur nach Einwilligung: Kursabruf bei Lang & Schwarz (nur ISINs) und Update-Prüfung bei GitHub (nur die Programmversion) |
| MCP-Server | lokal über stdio, nur lesend, Zugriff erst nach Bestätigung per Windows Hello; gibt Buchungen nur maskiert weiter |

Besonders interessant sind Wege, an Daten ohne Passwort zu kommen, Schwächen der Verschlüsselung oder der Sicherungen,
präparierte Import-Dateien (CSV, PDF, Kassenbons), die mehr tun als eingelesen zu werden, und Daten, die der MCP-Server
unmaskiert herausgibt.

Nicht als Lücke gilt, was voraussetzt, dass ein Angreifer bereits das entsperrte Windows-Konto oder das Passwort hat.
