# MoneyPenny – Bedienungsanleitung

MoneyPenny ist eine Finanzverwaltung für Windows. Du siehst darin alle Konten, Buchungen und Depots an einem Ort,
ordnest Ausgaben Kategorien zu und wertest aus, wohin dein Geld fließt. Alle Daten bleiben verschlüsselt auf deinem
Rechner – nichts wird in eine Cloud übertragen. Die einzige Ausnahme ist der optionale Zugang für Claude
([Kapitel 16](#16-mit-claude-arbeiten-mcp-server)): Nur wenn du ihn selbst einrichtest und Claude fragst, gehen
ausgewählte, teilweise maskierte Daten an dessen Cloud.

Die Bilder in dieser Anleitung zeigen die **Beispiel-Datenbank** mit erfundenen Daten (siehe
[Kapitel 15](#15-vorführversion-auf-dem-usb-stick)); sie werden mit `build\make-screenshots.ps1` erzeugt.

## Inhalt

1. [Erster Start](#1-erster-start)
2. [Die Oberfläche](#2-die-oberfläche)
3. [Übersicht](#3-übersicht)
4. [Konten](#4-konten)
5. [Buchungen](#5-buchungen)
6. [Import von Kontoauszügen](#6-import-von-kontoauszügen)
7. [Kategorien](#7-kategorien)
8. [Regeln](#8-regeln)
9. [Depots und Wertpapiere](#9-depots-und-wertpapiere)
10. [Auswertungen](#10-auswertungen)
11. [Meldungen](#11-meldungen)
12. [Einstellungen, Sicherheit und Backup](#12-einstellungen-sicherheit-und-backup)
13. [Typische Abläufe](#13-typische-abläufe)
14. [Häufige Fragen](#14-häufige-fragen)
15. [Vorführversion auf dem USB-Stick](#15-vorführversion-auf-dem-usb-stick)
16. [Mit Claude arbeiten (MCP-Server)](#16-mit-claude-arbeiten-mcp-server)
17. [Hinweise, Haftung und Lizenzen](#17-hinweise-haftung-und-lizenzen)

---

## 1. Erster Start

![Das Anmeldefenster – mit eingerichtetem Windows Hello kommt eine Schaltfläche dafür hinzu](images/anmeldung.png)

Beim ersten Start legst du ein **Passwort** fest (mindestens 8 Zeichen) und gibst es zur Sicherheit ein zweites Mal
ein. Mit diesem Passwort wird die Datenbank verschlüsselt.

> **Wichtig:** Merke dir das Passwort gut. Ohne Passwort lassen sich die Daten nicht öffnen – auch nicht aus einem
> Backup.

Bei jedem weiteren Start gibst du das Passwort ein. Hast du in den Einstellungen **Windows Hello** eingerichtet, kannst
du MoneyPenny stattdessen per Fingerabdruck, Gesichtserkennung oder PIN entsperren.

Danach begrüßt dich die Übersicht mit **„Los geht's!“**. Leg über **Erstes Konto anlegen** dein erstes Konto an, z. B.
dein Girokonto mit dem aktuellen Kontostand.

## 2. Die Oberfläche

### Menü

Links findest du das Menü mit allen Bereichen:

| Menüpunkt | Wofür |
|---|---|
| Übersicht | Nettovermögen, Monatsbilanz, Kontostände, letzte Buchungen |
| Konten | Girokonten, Tagesgeld, Kreditkarten, Kredite … anlegen und verwalten |
| Depots | Wertpapiere, Käufe und Verkäufe, Sparpläne, Kurse |
| Buchungen | Alle Buchungen suchen, filtern, bearbeiten und kategorisieren |
| Auswertungen | Einnahmen und Ausgaben, Kategorien, Vermögen, Depots, Budgets, Abos & Verträge |
| Import | Kontoauszüge (CSV oder PDF) übernehmen |
| Kategorien | Einnahme- und Ausgabenkategorien verwalten |
| Artikel | Was du laut Kassenbons kaufst – mit Kategorie und Preisverlauf |
| Regeln | Buchungen automatisch Kategorien zuordnen |
| Meldungen | Verlauf aller Hinweise seit dem Start |
| Einstellungen | Darstellung, Backup, Sicherheit, Passwort, Banken |

### Verlauf (Breadcrumbs)

Oben auf jeder Seite siehst du den Weg der zuletzt besuchten Seiten, z. B.
`Auswertungen › Buchungen (Lebensmittel, Okt 2026) › Konten`. Ein Klick auf einen Eintrag führt dich zurück, und die
Filter dort (Zeitraum, Konto, Kategorie, gewählter Reiter …) sind wieder so eingestellt wie beim Verlassen.

### Zeitraum wählen

Auf den Seiten **Buchungen**, **Auswertungen** und **Depots** wählst du oben den **Zeitraum**:

- Über die Auswahl die Abkürzungen **Dieser Monat**, **Letzter Monat**, **Dieses Jahr**, **Letzte 12 Monate**,
  **Letzte 3 Jahre**, einzelne Jahre oder **Alles**.
- Oder direkt **Von** und **Bis** eintragen – die Auswahl zeigt dann „Benutzerdefiniert“.
- Mit den Pfeilen links und rechts verschiebst du den Zeitraum um seine eigene Länge, z. B. von Oktober auf September.

### Meldungen und Glocke

Nach Aktionen wie einem Import erscheint unten eine kurze Meldung. Betrifft sie Buchungen, enthält sie oft einen Link
**Anzeigen**, der genau diese Buchungen öffnet. Alle Meldungen landen außerdem unter **Meldungen** (Glocke im Menü) –
auch die, die schon wieder verschwunden sind.

### Kurzinfos (Tooltips)

Fast jedes Feld, jede Auswahl und jede Schaltfläche hat eine **Kurzinfo**: Halte den Mauszeiger einen Moment darüber.
Sie erklärt, wozu das Element gut ist und welche Werte erlaubt sind – etwa das Format eines Betrags, was ein leeres
Feld bedeutet oder was ein Klick bewirkt. Auch Tabellenköpfe haben eine, z. B. was in „Ø Einstand“ eingerechnet ist.

Bei **Kennzahlen** zeigt die Kurzinfo die Rechnung als kleine Tabelle mit den aktuellen Zahlen: links die Posten, rechts
die Beträge, darunter das Ergebnis – etwa bei Nettovermögen, Verfügbar, Ausgaben und Sparquote auf der Übersicht, bei
Rendite und Realisiert im Depot und im Geldfluss-Diagramm. Graue Zeilen erklären den Wert darüber.

Selbsterklärende Schaltflächen wie „Abbrechen“ oder „Speichern“ haben keine. Bei einigen deaktivierten Schaltflächen
(z. B. „Löschen“ bei einer Systemkategorie) erklärt die Kurzinfo, warum sie nicht verfügbar sind.

Ist ein Feld oder Text zu schmal und endet mit „…“, steht der vollständige Wert **fett** oben in der Kurzinfo,
darunter die übliche Erklärung.

### Tastatur

- Öffnet sich ein Dialog, steht der Cursor schon im ersten sinnvollen Feld (bei Buchung und Umbuchung im Betrag); ein
  vorbelegter Wert ist markiert und wird durch Tippen ersetzt. Bei Löschdialogen und -rückfragen steht der Fokus auf
  **Abbrechen**, damit ein versehentliches Enter nichts löscht.
- Auf Seiten mit Suchfeld (Konten, Buchungen, Kategorien, Artikel, Regeln) steht der Cursor nach dem Wechsel im
  Suchfeld – du kannst sofort lostippen. Mit **Tab** geht es weiter in die Liste.
- Jede Schaltfläche, jedes Kästchen und jeder Menüpunkt mit Text lässt sich mit **Alt + unterstrichenem Buchstaben**
  auslösen. Die Unterstriche erscheinen, sobald du **Alt** drückst. Im Menü links z. B. **Alt+K** für Konten,
  **Alt+B** für Buchungen; in Dialogen **Alt+S** für Speichern und **Alt+A** für Abbrechen.
- **Enter** löst die Hauptschaltfläche eines Dialogs aus, **Esc** bricht ab.
- **F1** oder **Hilfe** unten in der Navigation öffnet diese Bedienungsanleitung als PDF (liegt der installierten Version bei).

## 3. Übersicht

![Die Übersicht mit Nettovermögen, verfügbarem Geld, Kontoständen und letzten Buchungen](images/uebersicht.png)

![Der Tooltip der Kachel „Verfügbar“: Rechnung seit Monatsbeginn, was noch fällig ist und die übliche variable Ausgabe](images/uebersicht-verfuegbar.png)

Die Startseite zeigt auf einen Blick:

| Bereich | Inhalt |
|---|---|
| Nettovermögen | Vermögen abzüglich Verbindlichkeiten (z. B. Kredite). Der Tooltip schlüsselt das Vermögen nach Kontoart und Depots auf. Gibt es Verträge der Altersvorsorge, steht ihre Summe als **davon Altersvorsorge** daneben; ob sie mitzählen, stellst du in den Einstellungen ein |
| Verfügbar | was von deinen **Girokonten** seit Monatsbeginn noch da ist: groß der heutige Saldo, darunter der Saldo zum Monatsende des Vormonats („Start“) und wie viel davon schon ausgegeben ist (auch als Balken). Gehalt, das Ende des Vormonats kam, steckt im Start – Anfang des Monats steht also nicht „0 € Einnahmen“ da. Der Tooltip zeigt die ganze Rechnung: Start + Einnahmen − Ausgaben − zurückgelegt (Umbuchungen auf Tagesgeld & Co.) − Wertpapiere = jetzt. Umbuchungen zwischen Girokonten zählen nicht. Darunter **noch fällig bis Monatsende**: erkannte regelmäßige Ausgaben der Girokonten (wie unter [Auswertungen › Abos & Verträge](#10-auswertungen)), deren Termin noch kommt oder in diesem Monat schon war, aber noch nicht gebucht ist – außerdem **Sparraten**: regelmäßige Umbuchungen von den Girokonten auf eigene Konten (z. B. monatlich aufs Tagesgeld) und Wertpapier-Sparpläne. Daneben steht, was danach **frei** bleibt. Umbuchungen zwischen zwei Girokonten gelten nicht als Sparrate. Gehalt und andere Einnahmen zählen dort bewusst nicht (das Gehalt am Monatsende ist für den Folgemonat), variable Ausgaben wie Lebensmittel auch nicht. Der Tooltip listet die Zahlungen, getrennt nach Ausgaben und Sparraten. Die letzte Zeile **voraussichtlich** zieht zusätzlich die üblichen variablen Ausgaben ab (Lebensmittel, Tanken … – alles ohne Fixkosten-Kategorie und ohne erkannte Abos): der Median der letzten 3 vollen Monate, umgelegt auf die restlichen Tage. Was du in diesem Monat schon ausgegeben hast, wird dabei nicht angerechnet – die Zahl ist bewusst vorsichtig. Fehlt einer der 3 Monate in den Daten, entfällt die Zeile. Ein **Klick** auf die Kachel öffnet Auswertungen › Abos & Verträge mit den letzten 3 Jahren (dem Zeitraum, aus dem die Kachel erkennt) – bei genau einem Girokonto nur für dieses; die Sparraten stehen dort in einem eigenen Abschnitt. Ohne Girokonto zeigt die Kachel die Einnahmen des Monats |
| Ausgaben | Ausgaben aller Konten im laufenden Monat, auch schon gebuchte mit späterem Datum. Der Pfeil darunter vergleicht den Monat **bis heute** mit dem Vormonat bis zum selben Tag, z. B. „ggü. 1.–23. Okt.“ – so wird ein laufender Monat nicht mit einem vollen verglichen, und eine vorausdatierte Miete verfälscht den Vergleich nicht. Der Tooltip zeigt beide Zeiträume, die Veränderung und – falls abweichend – den ganzen Monat |
| Sparquote | Sparquote und Bilanz des **letzten vollständigen Monats** – der laufende ist erst am Monatsende aussagekräftig. Der Tooltip rechnet vor: Einnahmen − Ausgaben = Bilanz, Sparquote = Bilanz ÷ Einnahmen |
| Hinweis „Jetzt zuordnen“ | erscheint, wenn Buchungen noch keine Kategorie haben – sie fehlen sonst in den Auswertungen |
| Kontostände | alle Konten mit Saldo einschließlich [Vormerkungen](#vormerkungen), bei Vormerkungen darunter „davon vorgemerkt“; **Alle anzeigen** führt zu den Konten |
| Letzte Buchungen | die neuesten Buchungen |

Oben rechts kannst du direkt eine **Neue Buchung** oder eine **Umbuchung** erfassen.

## 4. Konten

![Die Konten mit Salden und Aktionen](images/konten.png)

### Konto anlegen

![Der Dialog „Konto bearbeiten“](images/dialog-konto.png)

Über **Neues Konto** öffnet sich ein Dialog:

| Feld | Hinweis |
|---|---|
| Name | z. B. „Girokonto“ |
| Kontotyp | Girokonto, Tagesgeld, Festgeld, Sparkonto, Kreditkarte, Bargeld, Online-Wallet, Kredit / Darlehen, Bausparvertrag, VL-Sparen sowie für die [Altersvorsorge](#altersvorsorge) Direktversicherung, Riester-Vertrag und Kapitallebensversicherung |
| Bank | aus der Liste der Banken (unter Einstellungen erweiterbar); bei Bargeld und Online-Wallet nicht nötig. Bei Altersvorsorge heißt das Feld **Anbieter** und ist freiwillig |
| IBAN (optional) | Damit erkennt der Import automatisch, zu welchem Konto ein Auszug gehört. Bei Altersvorsorge steht hier stattdessen die **Vertragsnummer** |
| Anfangssaldo / Anfangsdatum | Kontostand zu einem Stichtag – ab da rechnet MoneyPenny weiter. Buchungen davor gelten als im Anfangssaldo enthalten: Sie erscheinen in der Buchungsliste ausgegraut und zählen nicht zum Kontostand. Für ein neues Festgeld oder einen Sparbrief das Anfangsdatum auf den Tag der Einzahlung (Wertstellung) oder früher setzen |
| Zinssatz, Fällig am | nur bei Konten mit Zinsen bzw. Laufzeit (Tagesgeld, Festgeld, Kredit …); bei Altersvorsorge **Rentenbeginn / Ablauf** |
| Farbe, Notizen | frei wählbar |

Kredite zählen als **Verbindlichkeiten** und mindern das Nettovermögen.

### Aktionen je Konto

Auf jeder Kontokarte findest du:

| Aktion | Wirkung |
|---|---|
| Buchungen anzeigen | öffnet die Buchungsliste, gefiltert auf dieses Konto |
| Neue Buchung auf diesem Konto | Buchung von Hand erfassen |
| Saldo mit Kontoauszug abgleichen | Kontostand laut Auszug eintragen – MoneyPenny zeigt die Differenz zum berechneten Saldo |
| Stand laut Standmitteilung erfassen | nur bei Altersvorsorge, statt des Abgleichs: Wert laut Mitteilung des Anbieters eintragen (siehe [Altersvorsorge](#altersvorsorge)) |
| Bearbeiten | Kontodaten ändern |
| Archivieren | Konto ausblenden (z. B. aufgelöst); mit **Archivierte anzeigen** wieder sichtbar |
| Löschen | nur möglich, solange das Konto keine Buchungen hat |

Das Datum auf der Karte zeigt die **jüngste importierte Buchung**. Der nächste Export aus dem Online-Banking sollte ab
diesem Tag beginnen.

Der große Betrag ist der **Kontostand einschließlich [Vormerkungen](#vormerkungen)** – sie sind bezahlt, nur von der Bank
noch nicht verarbeitet. Gibt es welche, steht darunter **davon vorgemerkt** mit ihrer Summe. Summen und Nettovermögen
rechnen mit demselben Stand. Nur der Saldenabgleich lässt Vormerkungen aus, weil der Kontoauszug sie noch nicht kennt.

### Saldenabgleich

Stimmt der Kontostand nicht mit der Bank überein? Über **Saldo mit Kontoauszug abgleichen** trägst du **Datum des
Auszugs** und **Kontostand laut Auszug** ein. MoneyPenny zeigt die Differenz und merkt sich den Abgleich unter
**Bisherige Abgleiche**. So siehst du, ab wann eine Buchung fehlt oder doppelt ist. Vormerkungen zählen dabei nicht mit –
sie stehen noch auf keinem Kontoauszug.

### Altersvorsorge

![Der Dialog „Stand erfassen“ eines Riester-Vertrags](images/dialog-standmitteilung.png)

**Direktversicherung**, **Riester-Vertrag** und **Kapitallebensversicherung** legst du als eigene Konten an. Ihr Wert
kommt aus der jährlichen **Standmitteilung** des Anbieters. MoneyPenny rechnet keine spätere Rente hoch, es zeigt nur, was
der Anbieter mitteilt.

| Was | So geht's |
|---|---|
| Vertrag anlegen | **Neues Konto**, Kontotyp z. B. „Riester-Vertrag“. Als Anfangssaldo den Wert einer Standmitteilung, als Vertragsbeginn deren Stichtag (oder den echten Vertragsbeginn mit 0,00). **Vertragsnummer** und **Rentenbeginn / Ablauf** eintragen |
| Stand erfassen | Auf der Kontokarte **Stand laut Standmitteilung erfassen**: Datum und Wert der Mitteilung. Bei der Kapitallebensversicherung den **Rückkaufswert** nehmen – das bekäme man bei Kündigung |
| Wertentwicklung | Die Differenz zum bisherigen Stand (Zulagen, Erträge, Beiträge des Arbeitgebers, Kosten) bucht MoneyPenny als **Wertentwicklung**. Sie zählt zum Kontostand, aber nicht zu Einnahmen, Ausgaben, Kategorien oder Budgets. In der Suche findest du sie mit `art:wert` |
| Bisherige Standmitteilungen | Der Dialog listet alle Mitteilungen mit ihrer Wertentwicklung. Löschst du eine oder trägst eine ältere nach, rechnet MoneyPenny alle Wertentwicklungen des Vertrags neu. Eine Wertentwicklung selbst lässt sich nicht bearbeiten |
| Beiträge vom Girokonto | Steht die Vertragsnummer im Verwendungszweck einer Abbuchung, wird sie beim Import zur **Umbuchung** auf den Vertrag (Vorschau: „Gegenbuchung wird angelegt“). Bereits importierte Beiträge ordnet **Umbuchungen finden** zu. Beiträge zählen dann als angelegt (Anlagequote) statt als Ausgabe |
| Zwischen zwei Mitteilungen | Wert = letzter mitgeteilter Stand plus seitdem gezahlte Beiträge. Erträge erscheinen erst mit der nächsten Mitteilung |
| Im Vermögen | Die Übersicht zeigt die Summe als **davon Altersvorsorge** im Nettovermögen; unter [Darstellung](#darstellung) abschaltbar. In der Vermögensaufteilung bilden die Verträge die Gruppe „Altersvorsorge“ |

Die Kontokarte zeigt Vertragsnummer und Rentenbeginn sowie das Datum der letzten Standmitteilung. Eine Direktversicherung
zahlt der Arbeitgeber aus dem Brutto: Es gibt keine Beiträge auf deinem Konto, der Wert wächst nur über die
Standmitteilungen.

## 5. Buchungen

### Liste, Suche und Filter

![Die Buchungsliste mit Suche, Zeitraum und Filtern](images/buchungen.png)

Die Buchungsliste zeigt Datum, Empfänger / Verwendungszweck, Kategorie, Konto, Betrag und Saldo. Unten stehen Anzahl,
Einnahmen, Ausgaben und Bilanz der gefilterten Buchungen (Umbuchungen zählen nicht mit).

| Filter | Wirkung |
|---|---|
| Suchfeld | sucht in allen Feldern (Empfänger, Verwendungszweck, Notiz, Buchungstext, IBAN, Konto, Kategorie, Tags, Importdatei, Betrag, Buchungsdatum); mit Kennungen, ODER, NICHT und Regex auch gezielt – siehe [Suche mit Kennungen](#suche-mit-kennungen-und-logik) |
| Zeitraum | siehe [Zeitraum wählen](#zeitraum-wählen) |
| Konto, Kategorie | nur Buchungen dieses Kontos bzw. dieser Kategorie |
| Nur unkategorisiert | nur Buchungen ohne Kategorie – ideal zum Aufräumen nach einem Import |
| Art | nur Einnahmen, Ausgaben, Umbuchungen oder Wertpapiere. Einnahme und Ausgabe unterscheiden sich nur im Vorzeichen des Betrags: Geld kommt herein (auch eine Erstattung) oder geht hinaus. Die Auswertungen rechnen anders – dort mindert eine Erstattung die Ausgaben ihrer Kategorie |
| Geändert | heute oder in den letzten 7 Tagen geändert – um gerade bearbeitete Buchungen wiederzufinden |
| Betrag von – bis | ohne Vorzeichen, findet Einnahmen und Ausgaben |

**Filter zurücksetzen** stellt alles auf den Ausgangszustand.

### Suche mit Kennungen und Logik

Ein Wort im Suchfeld sucht in allen Feldern (Groß-/Kleinschreibung egal). Mehrere Wörter mit Leerzeichen müssen alle
vorkommen. Mit einer **Kennung** davor suchst du nur in einem Feld: `t:urlaub` findet nur Tags. Das **Info-Symbol**
neben dem Suchfeld zeigt diese Übersicht in der App; ein Fehler im Suchtext (z. B. eine offene Klammer) steht mit der
Stelle unter dem Suchfeld, die Liste behält so lange das letzte Ergebnis.

Beim Tippen schlägt das Suchfeld passende Kennungen vor: Aus `ka` wird mit **Tab** oder **Enter** `kat:`. Nach dem
Doppelpunkt folgen die Werte des Felds – Kategorien mit Farbe und Pfad, Tags, Konten, Importdateien, die häufigsten
Empfänger, `ein`/`aus`/`umb`/`wp`, `ja`/`nein` und beim Datum heute, dieser Monat, Vormonat, dieses und letztes Jahr.
Sie werden auf das Getippte gefiltert; Werte mit Leerzeichen setzt die Suche in Anführungszeichen (`k:"Essen gehen"`).
**↑**/**↓** wählen, **Esc** schließt die Liste, **Strg+Leertaste** zeigt alle Kennungen. Bei einem freien Suchwort wie
`rewe` erscheint keine Liste.

| Kennung | Durchsucht |
|---|---|
| `t:` / `tag:` | Tags |
| `e:` / `empf:` | Empfänger bzw. Auftraggeber |
| `z:` / `zweck:` | Verwendungszweck |
| `bt:` | Buchungstext |
| `n:` / `notiz:` | Notizen der Buchung und ihrer Aufteilung |
| `k:` / `kat:` | Kategorie samt Oberkategorien (`k:wohnen` findet auch „Wohnen › Miete“) |
| `ko:` / `konto:` | Konto |
| `iban:` | IBAN der Gegenseite |
| `b:` / `betrag:` | Betrag ohne Vorzeichen |
| `kosten:` | `fix` (Fixkosten) oder `var` (variable Kosten) – dieselbe Regel wie in den Auswertungen |
| `art:` | `ein`, `aus`, `umb`, `wp`, `wert` – Einnahme, Ausgabe, Umbuchung, Wertpapierhandel, Wertentwicklung eines Vorsorgevertrags (Vorzeichen des Betrags, wie beim Filter **Art**) |
| `d:` / `datum:` | Buchungsdatum |
| `w:` / `valuta:` | Wertstellung |
| `angelegt:` | Tag, an dem die Buchung angelegt wurde |
| `geändert:` / `geaendert:` | Tag der letzten Änderung (oder Anlage) |
| `i:` / `import:` | Name der Importdatei, aus der die Buchung stammt |
| `aufgeteilt:` | `ja` oder `nein` – Buchung auf mehrere Kategorien aufgeteilt |
| `vorgemerkt:` | `ja` oder `nein` – [Vormerkung](#vormerkungen), von der Bank noch nicht gebucht |
| `bon:` | `ja` oder `nein` – Buchung mit verknüpftem Kassenbon |
| `artikel:` | Artikel aus dem verknüpften Kassenbon, Name oder Text auf dem Bon (`artikel:kaffee`); auch Begriffe ohne Kennung finden sie |
| `ohne:` | Feld ist leer: `ohne:k` (ohne Kategorie), `ohne:t` (ohne Tag), `ohne:n`, `ohne:e`, `ohne:z`, `ohne:bt`, `ohne:iban`, `ohne:i`, `ohne:w`, `ohne:artikel` |

| Eingabe | Bedeutung |
|---|---|
| `rewe edeka` | beide Begriffe (UND); auch `UND` oder `AND` |
| `rewe \| edeka` | einer der Begriffe (ODER); auch `ODER` oder `OR` |
| `-t:urlaub` | ohne diesen Begriff (NICHT); auch `NICHT` oder `NOT` |
| `(rewe \| edeka) b:>50` | Klammern; NICHT bindet stärker als UND, UND stärker als ODER |
| `"rewe markt"` | Phrase mit Leerzeichen |
| `t:=urlaub` | genau dieser Wert (nicht „Urlaub 2026“) |
| `z:/^SEPA.*Miete/` | Regex (Groß-/Kleinschreibung egal) |
| `b:>100`, `b:<=20`, `b:10..50` | Betrag größer, höchstens, von – bis (Grenzen eingeschlossen) |
| `d:7.10.2026`, `d:10.2026`, `d:2026` | ein Tag, ein Monat, ein Jahr (auch `2026-10-07`, `2026-10`) |
| `d:1.10.2026..15.10.2026`, `d:>=1.10.2026`, `d:<10.2026` | Datum von – bis, ab, vor (gilt für alle Datumsfelder) |
| `7.10.2026`, `10.2026` | ohne Kennung: Tag oder Monat des Buchungsdatums (ein einzelnes Jahr nicht, das wäre auch ein Betrag) |
| `art:ein \| art:aus` | alle Einnahmen und Ausgaben, ohne Umbuchungen und Wertpapierhandel |

Der Zeitraum oben auf der Seite gilt zusätzlich: Für Buchungen außerhalb davon den Zeitraum auf **Alles** stellen. Die Wörter `UND`, `ODER`, `NICHT` gelten nur in Großbuchstaben; „oder“ im Verwendungszweck wird normal gesucht. Ein
Doppelpunkt hinter einem unbekannten Wort bleibt Text (`12:30`). Eine aufgeteilte Buchung mit fixem und variablem Teil
erscheint unter `kosten:fix` und `kosten:var`; die Summe unten zeigt dann ihren Gesamtbetrag.

### Buchung erfassen und bearbeiten

![Der Dialog „Buchung bearbeiten“](images/dialog-buchung.png)

**Neue Buchung** öffnet den Buchungsdialog: oben **Ausgabe** oder **Einnahme**, dann Konto, Datum, Betrag,
Empfänger / Auftraggeber, Verwendungszweck und Kategorie.

- **Aufteilen:** Eine Buchung lässt sich auf mehrere Kategorien verteilen (z. B. ein Einkauf mit Lebensmitteln und
  Drogerie). **Zeile hinzufügen**, Beträge eintragen – „Noch zu verteilen“ zeigt den Rest.
- **Tags:** frei vergebene Stichworte, mit Komma getrennt, z. B. „Urlaub 2026“.
- **Regeln anwenden, wenn keine Kategorie gewählt ist:** lässt MoneyPenny die Kategorie über die Regeln bestimmen.
  Unabhängig davon zeigt der Dialog bei unkategorisierten Buchungen einen Vorschlag aus dem Verlauf
  ([Kategorie-Vorschlag](#kategorie-vorschlag-aus-dem-verlauf)).
- **Weitere Angaben:** Wertstellung, Buchungstext, IBAN der Gegenseite, Notizen.

Doppelklick oder Rechtsklick → **Bearbeiten** öffnet eine vorhandene Buchung.

### Vormerkungen

Wie bei der Bank gibt es Buchungen, die schon bezahlt, aber von der Bank noch nicht verarbeitet sind – etwa die
Kartenzahlung von heute.
Im Buchungsdialog schaltest du oben rechts **Vorgemerkt** ein. Die Buchung trägt dann in der Liste den Chip
**vorgemerkt**.

| Wo | Wirkung |
|---|---|
| Kontostand | zählt mit (das Geld ist bezahlt); die Kontokarte nennt ihre Summe als „davon vorgemerkt“. Nicht im Saldenabgleich |
| Auswertungen, Budgets | zählt mit; ein Hinweis nennt, wie viele Vormerkungen im Zeitraum enthalten sind |
| Automatiken | Umbuchungs-, Abo- und Dublettenerkennung sowie der Kategorie-Vorschlag lassen Vormerkungen aus |
| Import | die passende Bankzeile **bucht** die Vormerkung: Datum, Betrag und Texte kommen von der Bank, Kategorie, Aufteilung, Notiz und Tags bleiben (siehe [Vorschau prüfen](#vorschau-prüfen)) |

Passend ist eine Bankzeile mit gleichem Vorzeichen, gebucht höchstens 1 Tag vor bis 10 Tage nach der Vormerkung, und
entweder mit genau gleichem Betrag oder – bei gleichem Empfänger – mit bis zu 10 % (höchstens 5 €) Abweichung, etwa durch
Trinkgeld. Weicht der Betrag einer aufgeteilten Vormerkung ab, kommt die Differenz in eine eigene Zeile ohne Kategorie.

Bucht die Bank später – etwa eine Zusatzzahlung, die erst zum Monatsende abgeht –, bietet die Vorschau die Vormerkung bis
45 Tage danach noch an, wenn Betrag und Empfänger genau passen: als **Bucht vermutlich Vormerkung … (n Tage später)**,
aber **ohne Haken**. Setze ihn, wenn es dieselbe Zahlung ist.

Geht die Bankzeile an ein eigenes Konto (IBAN oder Vertragsnummer erkannt, siehe [Umbuchungen](#umbuchungen)), wird die
gebuchte Vormerkung zugleich zur **Umbuchung**: Ihre Kategorie entfällt, Notiz und Tags bleiben. **Import rückgängig**
stellt sie wieder als Vormerkung mit Kategorie her.

Reicht ein Import mehr als 10 Tage über eine Vormerkung hinaus, ohne sie zu buchen, meldet die Glocke beim Start und nach
jedem Import **Vormerkungen nicht gebucht**. Dann war es vielleicht bar bezahlt oder storniert: **Vorgemerkt** ausschalten
oder die Buchung löschen. Bei Konten ohne Import (z. B. Bargeld) gibt es diesen Hinweis nicht. Importierte Buchungen
lassen sich nicht vormerken.

### Kassenbons

Ein Kassenbon teilt eine Bankbuchung in seine Positionen auf – eine Zeile je Artikel mit dessen Kategorie, der Wocheneinkauf
zählt dann zum Teil als Lebensmittel, zum Teil als Drogerie – und merkt sich, was du zu welchem Preis gekauft hast. Alles bleibt auf diesem Rechner: Der Text wird mit der
in Windows eingebauten Texterkennung gelesen, nichts wird hochgeladen.

| Weg | So geht's |
|---|---|
| Buchungen → **Kassenbon …** | Foto (JPG, PNG, HEIC) oder PDF wählen |
| Datei auf das Fenster ziehen | Fotos öffnen immer den Bon-Dialog, PDFs, wenn sie weder Kontoauszug noch Depot-Beleg sind |
| Bon-Ordner | neue Dateien im überwachten Ordner werden gemeldet (siehe [Bon-Ordner](#bon-ordner)) |

**Der Bon-Dialog** zeigt links das Bild (mit Zoom) und rechts, was erkannt wurde:

| Bereich | Inhalt |
|---|---|
| Kopf | Händler, Kaufdatum, Summe; als Kaufdatum gilt zuerst der TSE-Zeitstempel der Kasse, dann ein Datum mit Uhrzeit – Zeitspannen aus Werbetexten („vom … bis …“) nie; darunter, ob der Text aus dem PDF oder aus der Texterkennung stammt und mit welchem Format er gelesen wurde. Daneben **Format anlegen …** bzw. **Format anpassen …** (siehe [Kassenbon-Formate](#kassenbon-formate)) |
| Bitte prüfen | Hinweise, z. B. wenn die Positionen nicht die Summe ergeben, ein Preis nicht lesbar war oder dieselbe Datei schon übernommen wurde |
| Positionen | Text auf dem Bon, **Artikel**, **Kategorie**, **Menge**, **Einzelpreis** und Betrag; unsichere Zeilen sind gelb. Ein Hinweis sagt, woher die Kategorie kommt („Bekannter Artikel“, „Übliche Kategorie bei …“). Mit Menge und Einzelpreis rechnet der Dialog den Betrag aus (3 × 1,99 = 5,97); danach lässt er sich noch überschreiben. **Rabattzeilen** sind eingerückt, siehe unten |
| Summenkontrolle | „Positionen … · Bon … ✓“ – grün, wenn alles aufgeht |
| Übernehmen als | **Passende Buchung aufteilen** (gleicher Betrag, bis 5 Tage nach dem Kauf), oder **als Vormerkung anlegen** (der nächste Kontoauszug bucht sie). Ein Bon gehört immer zu einer Buchung. Änderst du Kaufdatum oder Summe, sucht der Dialog neu. Wurde beim selben Händler bis 45 Tage vorher schon genau dieser Betrag gebucht, bietet er die Buchung mit an und warnt: vermutlich derselbe Einkauf, eine Vormerkung zählte ihn doppelt |

Die Kategorie einer Position ist immer die ihres Artikels – wählst du sie, gilt sie auch für künftige Käufe. Den Artikelnamen
darfst du lesbar machen („Tide Matjes Tomate & Apfel“ statt „Tide Matjes Tom&Apf“): Künftige Bons erkennen den Artikel
weiter am Text auf dem Bon. Bei einem bekannten Artikel **benennt ein neuer Name ihn um** – auf allen Bons und in allen
Zeilen dieses Bons; der Hinweis unter dem Namen sagt das an. Tippst du den Namen eines anderen Artikels dieses Händlers ein,
gehört die Position zu ihm – und er **merkt sich den Bontext**: Der nächste Bon mit diesem Text schlägt ihn direkt vor, auch
wenn es den früher angelegten Artikel noch gibt. Es gilt immer deine letzte Zuordnung. Pfand ist eine eigene Position. Steht auf dem Bon
„1,99 € x 3“, „3 x 1,99“ oder „0,55 x 4“, übernimmt MoneyPenny Menge und Einzelpreis und lässt diesen Teil aus dem
Artikelnamen weg. Der Preisverlauf eines Artikels nutzt den Einzelpreis. Weicht die Bankbuchung vom Bon ab (Trinkgeld, nicht
erkannte Zeile), kommt die Differenz in eine Zeile ohne Kategorie.

**Ähnliche Artikel:** Ist eine Position neu, gibt es beim selben Händler aber einen Artikel mit **ähnlichem** Bontext, steht
unter dem Artikelnamen **Ähnlich: „…“ – übernehmen**. Ein Klick ordnet die Position diesem Artikel zu (mit Name und Kategorie),
und er erkennt den Bontext künftig. Ohne Klick entsteht ein neuer Artikel. Als ähnlich gilt:

| Fall | Beispiel |
|---|---|
| gleich bis auf Leerzeichen | „H-MILCH“ ↔ „HMILCH“ |
| ein Wort abgekürzt (mindestens zwei Drittel davon) | „BIO TOMATENM.“ ↔ „BIO TOMATENMARK“ |
| wenige Buchstaben anders, gleicher Wortanfang (Lesefehler) | „APFEL GRON“ ↔ „APFEL GRÜN“ |

Nie ähnlich sind Texte mit anderen Zahlen („MILCH 1,5%“ ↔ „MILCH 3,5%“), andere Wörter („APFEL ROT“ ↔ „APFEL GRÜN“,
„BUTTER“ ↔ „BUTTERMILCH“) und sehr kurze Texte. Automatisch zugeordnet wird nie – nur vorgeschlagen.

**Rabatte** („Preisvorteil“, „Lidl Plus Rabatt“, „Coupon“ …) sind eigene, eingerückte Positionen wie auf dem Papierbon. Sie
haben keinen Artikel und zählen zur Kategorie der Position darüber – der Dialog zeigt sie als „Wie darüber: …“. Die Artikelzeile
behält so ihren regulären Preis (für den Preisverlauf), die Ausgaben des Artikels zählen den Rabatt mit. Hat die Erkennung sich
geirrt, schaltet das **Etikett-Symbol** einer Zeile zwischen Artikel und Rabatt um. Bei Bons aus älteren Versionen ist der
Rabatt noch im Preis der Position abgezogen.

Im **Buchungsdialog** zeigt eine Karte den verknüpften Bon. Darunter steht je Bon-Position eine Zeile: groß der Artikel,
klein seine Kategorie, Rabatte als eigene Zeile. **Bon anzeigen** öffnet den Bon mit Bild zum Ändern – die Buchung
wird dann neu aufgeteilt. Hängt der Bon an der falschen Buchung, wählst du im Bon unter
**Übernehmen als** eine andere; war die bisherige eine Vormerkung für diesen Bon, wird sie gelöscht. Solange ein Bon verknüpft ist, sind
Betrag und Aufteilung gesperrt. **Löschst du die Buchung, wird ihr Bon mit gelöscht** – die Rückfrage nennt ihn; Artikel, die
danach auf keinem Bon mehr stehen, verschwinden ebenfalls. In der Suche findet `bon:ja` Buchungen mit Bon, `artikel:kaffee`
solche mit diesem Artikel.

Tipps für gute Erkennung:

- Bon flach und gut beleuchtet fotografieren, ganz im Bild, ohne Schatten.
- Geht die Summe nicht auf, liest MoneyPenny das Bild in mehreren Größen und nimmt je Zeile den vollständig gelesenen Preis.
  Typische Lesefehler wie „o,73“ statt „0,73“ korrigiert es selbst. Bleibt genau ein Preis unlesbar, wird die Differenz zur
  Summe eingesetzt und die Zeile gelb markiert.
- Am zuverlässigsten ist ein **PDF mit Text**, z. B. aus einer Scanner-App (Microsoft Lens, Adobe Scan) oder ein digitaler
  Bon aus der App des Händlers. Bei Scanner-Apps die höchste Auflösung wählen.
- iPhone-Fotos (HEIC) liest Windows erst mit der kostenlosen Erweiterung **HEIF-Bilderweiterungen** aus dem Microsoft Store –
  sonst das Foto als JPG speichern.
- Mitgelieferte Formate gibt es für Lidl, Aldi und Edeka; andere Händler liest ein allgemeines Format. Für Händler, deren Bons
  schlecht erkannt werden, legst du ein eigenes Format an (siehe [Kassenbon-Formate](#kassenbon-formate)).

### Artikel

![Artikel aus Kassenbons mit Preisverlauf](images/artikel.png)

Die Seite **Artikel** listet alles, was du laut Kassenbons gekauft hast – mit Kategorie, Anzahl der Käufe und Summe. Rechts
siehst du zum gewählten Artikel den **Preisverlauf** (regulärer Preis je Stück bzw. kg) und die **Bons**, auf denen er steht.
Summe und Betrag sind nach Rabatt – der Tooltip am Betrag nennt den abgezogenen Rabatt. **Esc** in der Liste hebt die
Auswahl auf und blendet die Details aus.

**Bons ohne Buchung:** Ältere Versionen konnten einen Bon nur ablegen, von der Buchung lösen oder ihn beim Löschen der Buchung
zurücklassen. Solche Bons nennt ein Hinweis oben auf der Seite – ihre Artikel zählen mit, obwohl kein Geld geflossen ist.
**Verknüpfen …** öffnet den Bon; dort wählst du die passende Buchung. Ist derselbe Einkauf schon mit Buchung erfasst (doppelt
eingelesen), entfernt der **Papierkorb** den Bon nach einer Rückfrage.

| Liste | Wirkung |
|---|---|
| Suche | filtert nach Name, Kategorie und Händler |
| Nach Kategorie gruppieren | fasst die Artikel je Kategorie zusammen, mit Zahl der Artikel und Summe im Gruppenkopf; „Ohne Kategorie“ steht oben. Die Einstellung bleibt gespeichert |
| Nur ohne Kategorie (n) | zeigt nur Artikel, die noch keine Kategorie haben – zum Einsortieren |
| Strg-/Umschalt-Klick, Strg+A | markiert mehrere Artikel; unten erscheinen die Aktionen für die Markierung. Beim Suchen und Filtern bleiben sichtbare Artikel markiert |
| Mögliche Doppelte (n) … | Paare von Artikeln **desselben Händlers** mit ähnlichem Bontext (wie beim Bon, siehe [Kassenbons](#kassenbons)). Je Paar: **Zusammenführen …** öffnet den bekannten Dialog (Ziel: der Artikel mit mehr Käufen), **Nicht doppelt** merkt sich das Paar dauerhaft, es kommt nicht wieder. Beides gilt sofort; ausgegraut, wenn es keine Paare gibt |

**Gleichartige Artikel bündeln** – zum Beispiel „JA H-Milch 1,5%“, „Weihenstephan Milch“ und „Milch 3,5%“:

| Aktion (markierte Artikel) | Wirkung |
|---|---|
| Kategorie zuordnen … | gibt allen dieselbe Kategorie; eine fehlende (z. B. „Lebensmittel › Milch“) legst du im Kategorie-Feld direkt an. Mit **Verknüpfte Buchungen neu aufteilen** werden Buchungen mit Bon danach neu aufgeteilt; die Meldung bietet **Anzeigen** für diese Buchungen |
| Zusammenführen … | macht aus mehreren Artikeln einen (ab zwei markierten): Du wählst, welcher bestehen bleibt (vorbelegt: der mit den meisten Käufen) und kannst ihn umbenennen; seine Kategorie bleibt. Alle Käufe gehören danach zu ihm |
| Papierkorb (Entf) | entfernt markierte Artikel **ohne Käufe** (Anzeige „0 Käufe“) nach einer Rückfrage. Artikel mit Käufen lassen sich nicht entfernen, nur zusammenführen |

Kategorie oder Zusammenführen? Verschiedene Produkte (Vollmilch, H-Milch, Hafermilch) bekommen dieselbe **Kategorie** und
bleiben einzeln mit eigenem Preisverlauf. **Zusammenführen** ist für denselben Artikel unter verschiedenen Bontexten,
etwa bei zwei Händlern. Der zusammengeführte Artikel **erkennt die Bontexte** der anderen weiter: Neue Bons mit diesen
Texten landen bei ihm, statt wieder einen eigenen Artikel anzulegen. In den Details steht dann „Erkennt auch: …“ – ebenso
für Bontexte, die du im Bon-Dialog diesem Artikel zugeordnet hast.

| Aktion (gewählter Artikel) | Wirkung |
|---|---|
| Bearbeiten | Name und Kategorie ändern oder mit einem anderen Artikel **zusammenführen** (z. B. „H-MILCH“ in „Milch 1,5%“) – alle Käufe gehören danach zum gewählten Artikel, er erkennt auch den Bontext „H-MILCH“ |
| Verknüpfte Buchungen neu aufteilen | im Bearbeiten-Dialog: Buchungen mit Bon nach den aktuellen Artikelkategorien neu aufteilen |
| Aufteilungen neu berechnen | dasselbe direkt für den gewählten Artikel – z. B. wenn du eine Rückfrage dazu einmal verneint hast |

**Bons zum Artikel:** Unter dem Preisverlauf steht eine Zeile je Bon mit Datum, Händler, Menge, Preis je Einheit und Betrag
(steht der Artikel mehrmals auf einem Bon, zusammengezählt; der Tooltip nennt die Bonsumme). Der gewählte Bon – anfangs der
jüngste – erscheint rechts daneben mit **Bild** und allen **Positionen**; die Zeilen des Artikels sind hervorgehoben. Ein
Klick aufs Bild (oder die Lupe) zeigt es groß mit Zoom, das Stift-Symbol öffnet den Bon zum Bearbeiten, das Bank-Symbol
zeigt die **Buchung**, die der Bon aufteilt (ausgegraut bei einem Bon ohne Buchung, siehe oben).

Änderst du im Bon-Dialog die Kategorie eines bekannten Artikels, fragt MoneyPenny, ob weitere Buchungen mit diesem Artikel
neu aufgeteilt werden sollen. Ordnest du dort eine Position einem anderen Artikel zu und steht der bisherige danach auf keinem
Bon mehr, wird er automatisch entfernt; die Meldung nach dem Speichern nennt ihn.

### Rechtsklick-Menü

| Eintrag | Wirkung |
|---|---|
| Bearbeiten | Buchung ändern |
| Kategorie zuordnen … | Kategorie wählen |
| Regel aus dieser Buchung … | neue Regel mit Empfänger und Kategorie dieser Buchung vorbelegen |
| Löschen | Buchung entfernen, samt verknüpftem Kassenbon |

### Mehrere Buchungen auf einmal

Mit **Strg**- oder **Umschalt**-Klick markierst du mehrere Buchungen. Unten erscheint dann **Kategorie zuordnen …**,
um allen dieselbe Kategorie zu geben, und **Markierung aufheben**.

**Bearbeiten** (Enter oder Rechtsklick → **Bearbeiten**) öffnet bei mehreren markierten Buchungen einen gemeinsamen
Dialog. Er ändert nur, was für alle gleich sein darf:

| Feld | Verhalten |
|---|---|
| Kategorie | Haben alle dieselbe, ist sie vorausgewählt, sonst steht dort **Unterschiedlich**. Aufgeteilte Buchungen, Umbuchungen und Wertpapierbuchungen behalten ihre Kategorie; das meldet der Dialog |
| Notiz | Ersetzt die Notiz aller Buchungen. Ein geleertes Feld löscht sie bei allen |
| Tags | Das Feld zeigt nur Tags, die **alle** Buchungen haben. Hinzugefügte Tags erhalten alle, entfernte verlieren alle; weitere Tags einzelner Buchungen bleiben bestehen |

Betrag, Datum, Konto, Empfänger, Verwendungszweck und die übrigen Angaben gelten je Buchung und erscheinen hier nicht.
Gespeichert wird nur, was du angefasst hast; Felder mit **Unterschiedlich** bleiben unverändert. Ein Doppelklick ohne
Strg wählt zuerst nur eine Zeile aus und öffnet deshalb den normalen Dialog.

### Umbuchungen

![Der Dialog „Neue Umbuchung“](images/dialog-umbuchung.png)

Geld, das zwischen deinen eigenen Konten fließt (z. B. Girokonto → Tagesgeld), ist eine **Umbuchung**. Sie zählt weder
als Einnahme noch als Ausgabe. Über **Umbuchung** erfasst du sie mit **Von Konto**, **Nach Konto**, Datum und Betrag;
**Richtung tauschen** dreht die Richtung um.

In der Buchungsliste steht bei Umbuchungen ein Pfeil vor der Gegenseite: **→ Sparbrief** bei der Abbuchung,
**← Extra-Konto** bei der Gutschrift. Die Spalte **Konto** nennt das Konto der Buchung selbst.

Liegt eine gespeicherte Buchung oder Umbuchung vor dem Anfangsdatum ihres Kontos, fragt MoneyPenny nach, ob das
Anfangsdatum vorgezogen werden soll – sonst zählt sie nicht zum Kontostand. Beim Vorziehen bleibt der Stand aller
übrigen Buchungen gleich; nur die neue kommt hinzu.

#### Umbuchungen beim Import

Der Import erkennt Umbuchungen auf zwei Wegen:

| Erkannt an | Wirkung |
|---|---|
| Gegenbuchung schon vorhanden | gleicher Betrag mit umgekehrtem Vorzeichen auf einem anderen eigenen Konto, höchstens drei Tage auseinander – beide werden verknüpft |
| IBAN eines eigenen Kontos | steht die IBAN eines anderen eigenen Kontos in der Gegen-IBAN oder im Verwendungszweck (die ING schreibt z. B. „DE… an DE…“), sucht MoneyPenny die Gegenbuchung nur auf diesem Konto. Fehlt sie dort, wird sie **angelegt** – praktisch für Sparbrief oder Festgeld ohne eigenen Kontoauszug |

Die IBAN muss dafür beim Konto hinterlegt sein. In der Vorschau steht dann „Umbuchung an Sparbrief, Gegenbuchung wird
angelegt“; ohne Haken wird die Zeile eine normale Buchung. **Rückgängig** entfernt angelegte Gegenbuchungen wieder.

Hast du eine Umbuchung schon von Hand erfasst oder wurde ihre Gegenbuchung angelegt, und die Bankzeile kommt später per
Kontoauszug, entsteht keine zweite Buchung: Die Zeile hat den Status **Ergänzt Umbuchung**, die vorhandene Buchung
übernimmt Datum, Texte und Fingerabdruck der Bank und bleibt verknüpft. Das gilt auch, wenn du später doch einen Auszug
für den Sparbrief importierst.

**Werkzeuge → Umbuchungen finden** holt nach, was beim Import nicht erkannt wurde: Paare aus zwei vorhandenen Buchungen
und Buchungen, die per IBAN ein eigenes Konto ohne Gegenbuchung nennen (z. B. importiert, bevor die IBAN beim Konto
eingetragen war). Für sie wird die Gegenbuchung beim Bestätigen angelegt.

### Werkzeuge

| Werkzeug | Wirkung |
|---|---|
| Suchen & Ersetzen | Text in Empfänger, Verwendungszweck oder Notiz ersetzen – mit **Treffer zählen** vorher prüfen. Ein einfacher Suchtext wird vorbelegt, ein Ausdruck mit Kennung oder Operator nicht |
| Regeln anwenden | unkategorisierte Buchungen per Regel zuordnen |
| Umbuchungen finden | Buchungspaare zwischen eigenen Konten als Umbuchung verknüpfen; fehlt bei einer Buchung mit eigener IBAN die Gegenbuchung, wird sie angelegt |

Erscheint der Hinweis **Umlaute reparieren …**, enthalten einige Buchungen beschädigte Umlaute (�) – meist, weil eine
Importdatei vorher in einem Editor geöffnet war. Der Dialog schlägt Korrekturen vor und kann sie für künftige Importe
merken.

## 6. Import von Kontoauszügen

![Die Importseite](images/import.png)

### Datei laden

Auf der Seite **Import** wählst du über **Datei wählen …** einen Kontoauszug als **CSV** (Export aus dem Online-Banking)
oder **PDF** – oder ziehst die Datei einfach auf die Seite. Exporte und Auszüge der **ING** werden automatisch erkannt,
samt Konto (über die IBAN). Depot-Belege landen von hier aus direkt im passenden Depot.

Ist MoneyPenny mit dem Installer eingerichtet, kannst du eine CSV-Datei auch per Rechtsklick → **Öffnen mit** →
MoneyPenny öffnen.

### Vorschau prüfen

| Element | Bedeutung |
|---|---|
| In Konto importieren | Zielkonto; bei bekannter IBAN schon gewählt |
| Bisher importiert bis | jüngste schon importierte Buchung dieses Kontos |
| Importprofil | Aufbau der CSV-Datei (siehe unten) |
| Status | neu, bereits importiert (Dublette), **Bucht Vormerkung**, **Ergänzt Depot-Buchung** oder **Ergänzt Umbuchung** (eine schon erfasste Umbuchung übernimmt die Bankdaten, siehe [Umbuchungen](#umbuchungen)) |
| Kategorie / Umbuchung | Vorschlag aus den Regeln oder aus dem Verlauf (siehe [Regeln](#8-regeln)) bzw. erkannte Umbuchung – „Umbuchung mit …“ verknüpft mit einer vorhandenen Buchung, „Umbuchung an …, Gegenbuchung wird angelegt“ legt sie auf dem per IBAN erkannten Konto an. Kann hier noch geändert werden |
| Bucht Vormerkung … | die Zeile gehört zu einer [Vormerkung](#vormerkungen); mit Haken wird sie gebucht und behält ihre Kategorie – ist die Zeile zugleich eine Umbuchung, wird die Vormerkung zur Umbuchung (ohne Kategorie). Ohne Haken entsteht eine neue Buchung, die Vormerkung bleibt stehen. **Bucht vermutlich Vormerkung …** (ohne Haken): Betrag und Empfänger passen, die Bank buchte aber erst nach den üblichen 10 Tagen |
| Bereits importierte zeigen | auch die erkannten Dubletten anzeigen |
| Alle / Keine | alle Zeilen an- bzw. abwählen |

Mit **… Buchung(en) importieren** übernimmst du die markierten Zeilen. Doppelte Buchungen werden erkannt – du kannst
den Exportzeitraum also ruhig etwas großzügiger wählen.

### Auffällige Buchungen

Nach dem Import prüft MoneyPenny die neuen Buchungen und weist in der Meldung darauf hin, wenn etwas auffällt – zum
Beispiel „Auffällig: 1 neuer Lastschrift-Empfänger, 1 ungewöhnlich hohe Buchung“. **Anzeigen** in der Meldung führt dann
genau zu diesen Buchungen.

| Hinweis | Wann |
|---|---|
| Neuer Lastschrift-Empfänger | erste Lastschrift an diese Gegenpartei, über alle Konten hinweg (so fällt ein unbekanntes Abo oder eine fremde Abbuchung auf) |
| Ungewöhnlich hohe Buchung | Ausgabe über dem Dreifachen des üblichen Betrags dieser Gegenpartei (mindestens 100 €). Gibt es zu ihr noch kaum frühere Buchungen, gilt eine Ausgabe ab einem festen Betrag als hoch – standardmäßig 500 €, einstellbar unter **Einstellungen → Auffällige Buchungen beim Import** |

Einnahmen und der erste Import in ein leeres Konto werden nicht geprüft – dort wäre sonst alles „neu“.

### Import rückgängig machen

Unter **Bisherige Importe** stehen alle früheren Importe. **Rückgängig** entfernt alle Buchungen eines Imports wieder.
Vormerkungen, die der Import gebucht hat, werden wieder zu Vormerkungen im Stand vor dem Import. Hängt an einer Buchung des
Imports inzwischen ein Kassenbon, wird sie ebenfalls **zur Vormerkung**, statt gelöscht zu werden: Der Bon bleibt mit allen
Artikeln erhalten, und importierst du den Kontoauszug erneut, bucht die Bankzeile die Vormerkung wieder.

### Andere Banken: Importprofile

Für CSV-Dateien anderer Banken legst du ein **Importprofil** an (**Neues Profil**). Am besten erst die Datei laden,
dann das Profil anlegen – dann sind die Spalten gleich mit Namen sichtbar.

| Einstellung | Hinweis |
|---|---|
| Zeichensatz, Trennzeichen, Dezimaltrennzeichen, Datumsformat | so, wie die Bank die Datei schreibt |
| Kopfzeile beginnt mit | überspringt Infozeilen am Anfang der Datei |
| Infozeile mit der IBAN | damit das Konto automatisch erkannt wird |
| Spaltenzuordnung | welche Spalte Datum, Betrag, Empfänger … enthält |
| Vorzeichen umdrehen | falls Ausgaben in der Datei positiv stehen |
| Probelauf | zeigt, wie die ersten Zeilen eingelesen werden |

Erkennt MoneyPenny eine **neue Kopfzeile**, schlägt es eine Zuordnung vor. Prüfe sie und bestätige mit **Zuordnung ist
korrekt – für diese Kopfzeile merken**. Beim nächsten Mal wird sie ohne Nachfrage verwendet.

## 7. Kategorien

![Kategorien mit Unterkategorien und Farben](images/kategorien.png)

Kategorien sind in **Ausgaben** und **Einnahmen** getrennt und beliebig tief verschachtelt (z. B. Wohnen › Strom).
Unterkategorien erben die Art (Einnahme/Ausgabe) und eine Abstufung der Farbe ihrer Hauptkategorie.

Links wählst du eine Kategorie aus, rechts bearbeitest du sie:

| Feld | Hinweis |
|---|---|
| Name | frei wählbar |
| Übergeordnete Kategorie | macht sie zur Unterkategorie |
| Art | Einnahme oder Ausgabe |
| Farbe | nur bei Hauptkategorien; Unterkategorien erhalten Abstufungen |
| Fixkosten | für regelmäßige, kaum beeinflussbare Ausgaben (Miete, Versicherungen) – erscheinen in den Auswertungen getrennt |
| Steuerrelevant | für Kategorien, die du in der Steuererklärung brauchst (z. B. Handwerker, Spenden) – sie erscheinen im Reiter **Steuern** der Auswertungen. Unterkategorien erben das Merkmal; im Kategorienbaum zeigt ein Chip „Steuer“, welche markiert sind |

**Speichern** übernimmt die Änderungen, **Verwerfen** verwirft sie. **Unterkategorie anlegen** legt darunter eine neue
Kategorie an. Beim **Löschen** fragt MoneyPenny nach einer **Ersatzkategorie** für die betroffenen Buchungen.
Systemkategorien lassen sich umbenennen, aber nicht löschen.

**Unbenutzte entfernen …** (oben rechts) sammelt alle Kategorien, an denen nichts hängt – keine Buchungen, Regeln,
Budgets, Artikel oder Daueraufträge, auch nicht in ihren Unterkategorien. Das passiert etwa, wenn du Artikel in andere
Kategorien umgehängt hast. Im Dialog sind alle vorausgewählt. Wählst du eine Unterkategorie ab, bleiben auch die
Kategorien darüber stehen; wählst du eine Kategorie aus, kommen ihre Unterkategorien mit. Gelöscht wird erst mit
**Entfernen**, und dabei prüft MoneyPenny noch einmal, ob eine Kategorie inzwischen verwendet wird.

Auswahlfelder und Listen zeigen bei einer Unterkategorie ihren Namen und klein darunter die übergeordneten Kategorien.
Neue Kategorien kannst du auch direkt in jeder Kategorieauswahl anlegen – Farbe und Reihenfolge passt du später hier an.

## 8. Regeln

![Regeln für die automatische Kategorisierung](images/regeln.png)

Regeln ordnen Buchungen automatisch einer Kategorie zu – beim Import und auf Wunsch nachträglich.

### Regel anlegen

![Der Dialog „Neue Regel“](images/dialog-regel.png)

**Neue Regel** oder – schneller – in der Buchungsliste per Rechtsklick **Regel aus dieser Buchung …**:

1. **Name**, z. B. „Stadtwerke → Strom“.
2. **Wenn alle Bedingungen zutreffen …** – z. B. Empfänger enthält „Stadtwerke“ und Betrag zwischen -100,00 und
   -50,00. Beträge haben Vorzeichen: Ausgaben sind negativ.
3. **… dann diese Kategorie zuordnen.**
4. **Gilt für:** alle Konten oder nur ein bestimmtes.
5. **Treffer prüfen** zeigt, welche Buchungen die Regel erfasst.

Beim Speichern wird die Regel auf alle Buchungen **ohne** Kategorie angewendet. Bereits kategorisierte Buchungen bleiben
unverändert.

### Reihenfolge

Die erste passende Regel von oben gewinnt. Mit den Pfeilen **Nach oben (früher prüfen)** und **Nach unten** legst du
die Reihenfolge fest. Über **Aktiv** schaltest du eine Regel ab, ohne sie zu löschen. **Jetzt anwenden** wendet alle
Regeln auf die unkategorisierten Buchungen an.

### Kategorie-Vorschlag aus dem Verlauf

Ohne passende Regel lernt MoneyPenny aus deinen bereits kategorisierten Buchungen. Hat eine neue oder unkategorisierte
Buchung dieselbe Gegenseite wie frühere, schlägt die App die Kategorie vor, die dort meistens verwendet wurde – mit
Begründung, z. B. „Vorschlag aus Verlauf: 7 von 8 Buchungen bei dieser Gegenseite“.

- **Mindestens 2 frühere Buchungen**, und **mindestens 90 %** davon in derselben Kategorie. Neuere Buchungen zählen
  mehr, damit Umsortieren wirkt.
- **Ausgaben und Einnahmen getrennt:** Eine Einnahme lernt nicht aus Ausgaben.
- **Zahlungsdienste:** Bei PayPal, Amazon Pay oder Klarna zählt der Händler dahinter. „PAYPAL \*Musterladen“ wird wie
  „Musterladen“ gelesen; ein führendes „VISA“ spielt keine Rolle.

**Regeln haben Vorrang** und setzen die Kategorie automatisch. Vorschläge aus dem Verlauf setzen nie von selbst: Sie
werden nur vorbelegt bzw. angezeigt und müssen übernommen werden.

#### Im Import

In der Vorschau ist die Kategorie vorbelegt. Die Zeile zeigt kursiv „Vorschlag aus Verlauf: 7 von 8 Buchungen …“
statt eines Regelnamens, und die Zusammenfassung nennt die Anzahl der Vorschläge. Prüfe sie vor dem Übernehmen und
ändere sie bei Bedarf.

#### Im Buchungsdialog

Ist eine Buchung unkategorisiert und nicht aufgeteilt, erscheint ein Hinweis „Vorschlag: …“. Das gilt auch für eine
neue Buchung, sobald Gegenseite und Betrag eingegeben sind.

- **Übernehmen** setzt die Kategorie nur im Dialog. Gespeichert wird erst mit **Speichern**.
- **Als Regel anlegen** öffnet den Regel-Editor, vorbelegt mit „Gegenseite enthält …“ und dem Vorzeichen des Betrags
  (Ausgabe: 0 oder kleiner, Einnahme: 0 oder größer). Die Betragsbedingung kannst du löschen. Nach dem Speichern der
  Regel übernimmt der Dialog deren Kategorie.

#### Kein Vorschlag

Bei diesen Buchungen schlägt MoneyPenny nichts vor:

- Umbuchungen und Wertpapierbuchungen,
- aufgeteilte Buchungen,
- PayPal-Lastschriften, deren Gegenseite keinen Händler nennt,
- Gegenseiten, die noch nicht im Verlauf vorkommen.

## 9. Depots und Wertpapiere

![Ein Depot mit Kennzahlen und Positionen](images/depots.png)

### Depot anlegen

**Neues Depot**: Name, Bank, Depotnummer (optional) und **Verrechnungskonto**. Auf diesem Konto bucht MoneyPenny Käufe,
Verkäufe, Dividenden und Gebühren automatisch.

### Belege der ING einlesen

PDF-Abrechnungen, Ertragsabrechnungen und Depotauszüge der ING kannst du über die Schaltfläche auf der Depotkarte
einlesen – oder einfach auf die Depotseite (oder die Importseite) ziehen. MoneyPenny legt die Transaktionen und
fehlende Wertpapiere an.

Ein **Depotauszug** wird mit dem Bestand in MoneyPenny verglichen (**Laut Auszug** / **In MoneyPenny**). Abweichungen
werden nicht automatisch korrigiert – fehlende Käufe bitte über die passenden Belege oder von Hand erfassen. Die Kurse
aus dem Auszug lassen sich übernehmen.

### Depotkarte und Kennzahlen

| Kennzahl | Bedeutung |
|---|---|
| Depotwert | aktueller Wert aller Positionen |
| Einstand | was du für die Positionen bezahlt hast |
| Unrealisiert | Gewinn/Verlust der noch gehaltenen Positionen |
| Realisiert (Verkäufe) | Gewinn/Verlust aus Verkäufen. Der Tooltip nennt dazu die Gebühren und die laufenden Fondskosten (TER) |
| Gebühren, Dividenden | dieses Jahr und gesamt |
| Rendite p. a. (IRR) | geldgewichtete Rendite pro Jahr – berücksichtigt, wann wie viel investiert war. Der Tooltip stellt IRR, einfache und zeitgewichtete Rendite mit Wert und Bedeutung untereinander |
| zeitgewichtet | darunter: Rendite nur aus der Wertentwicklung der Anlagen, unabhängig davon, wann du Geld eingezahlt hast – vergleichbar mit einem Index oder Fonds (ab einem Jahr als „p. a.“). Erscheint nur bei lückenloser Kurshistorie: Jede gehaltene Position braucht an jedem Bewertungstag einen Kurs, der höchstens 10 Tage alt ist (**Kurshistorie laden** hilft) |
| TER ≈ … / Jahr | laufende Kosten der Fonds, ETFs und ETCs: Wert mal TER. Erscheint, sobald bei einem Wertpapier die TER erfasst ist; fehlt sie bei Positionen, weist der Tooltip der Kachel darauf hin |

### Positionen

Die Tabelle zeigt je Wertpapier Stück, Ø Einstand, Kurs, Veränderung seit Vortag, Wert und G/V. Pro Position kannst du
**Kaufen**, **Verkaufen** oder einen **Kurs erfassen**. Ein Klick zeigt den Kursverlauf im gewählten Zeitraum; **×** neben
seinem Titel oder **Esc** in der Tabelle schließt ihn wieder, und die Tabelle bekommt den Platz zurück.

Die Positionen sind nach Art gruppiert (Aktien, ETFs, …). Das **Diagramm-Symbol** in einer Gruppenzeile zeigt den
**Wertverlauf der ganzen Gruppe**: Wert und Einstand im gewählten Zeitraum, dazu die Veränderung aufgeteilt in eingezahltes
Geld und Kursentwicklung, Gewinn/Verlust und den Anteil am Depot. Verkaufte Wertpapiere der Art zählen für die Zeit mit,
in der sie im Depot lagen. **In Auswertungen öffnen** springt zu Auswertungen → Depots mit diesem Depot – dort steht der
Verlauf des ganzen Depots samt Rendite und Dividenden.

### Transaktionen von Hand erfassen

![Der Dialog „Neue Depot-Transaktion“](images/dialog-depot-transaktion.png)

Über **+** auf der Depotkarte: Art (Kauf, Verkauf, Dividende / Ausschüttung, Gebühr, Steuer / Erstattung,
Vorabpauschale, Split, Einlieferung, Auslieferung), Datum, Wertpapier, Stück,
Kurs, Gebühren und Steuern. Unter **Weitere Angaben** gibt es den Sparplan und **Freistellungsauftrag verbraucht (laut
Abrechnung)**.

### Sparpläne

**Neuer Sparplan**: Wertpapier, Sparbetrag, Intervall, Tag, erste Ausführung und optional ein Ende. MoneyPenny zeigt
**offene Termine**. Ein Klick darauf ordnet den passenden importierten Kauf zu oder markiert den Termin als nicht
ausgeführt.

### Wertpapiere & Kurse

| Aktion | Wirkung |
|---|---|
| Kurse aktualisieren | holt aktuelle Kurse bei Lang & Schwarz (vorher einmalig zustimmen, siehe Einstellungen) |
| Kurshistorie laden | lädt Tageskurse ab dem ersten Kauf nach – für Vermögensverlauf und Auswertungen |
| Kurs erfassen / Kurshistorie | Kurse von Hand eintragen oder löschen |
| Neues Wertpapier | Name, ISIN, WKN, Typ, Anlageklasse, Ertragsverwendung, bei Fonds, ETFs und ETCs optional die **TER** (laufende Kosten pro Jahr in Prozent, z. B. 0,20). Typ „ETC“ für börsengehandelte Rohstoffe, „Edelmetall“ für Barren und Münzen (siehe unten) |

### Edelmetalle und ETCs

**ETCs** (z. B. auf Gold oder Silber) haben eine ISIN und werden wie jedes andere Wertpapier angelegt: Typ **ETC**, die
Anlageklasse „Rohstoffe“ ist vorbelegt. Kurse kommen wie gewohnt von Lang & Schwarz.

**Physische Barren und Münzen** haben keine ISIN. So erfasst du sie:

1. Unter **Konten** ein Konto vom Typ **Bargeld** anlegen (falls du keines hast) und unter **Depots** ein Depot dafür
   anlegen, z. B. „Tresor“, mit **Keine Bank** und diesem Konto als Verrechnungskonto.
2. **Neues Wertpapier** mit Typ **Edelmetall**: Name (z. B. „Maple Leaf 1 oz“), **Metall** (Gold oder Silber) und
   **Feingewicht je Stück** in Gramm. Die **Vorlage Stückelung** füllt das Gewicht für übliche Größen vor (1 Unze, ½ Unze,
   ¼ Unze, 1 g, 10 g, 100 g, 1 kg). Verschiedene Stückelungen legst du als getrennte Wertpapiere an.
3. Im Depot **+** → **Einlieferung**: Datum, Wertpapier, Stück und als **Kurs** den Preis je Stück, den du bezahlt hast.
   Eine Einlieferung bucht nichts auf dem Verrechnungskonto – das passt, wenn du bar gekauft hast. Die Notiz (Weitere
   Angaben) eignet sich für „bar gekauft, ohne Beleg“.

Den aktuellen Wert berechnet MoneyPenny aus dem Gold- bzw. Silberpreis je Feinunze bei Lang & Schwarz und deinem
Feingewicht. Bei **Kurse aktualisieren** und **Kurshistorie laden** wird dafür nur die Kennung des Metallpreises
übertragen – keine Gewichte, Stückzahlen oder Beträge. Einen Kurs von Hand kannst du weiterhin erfassen; am selben Tag hat er Vorrang.

In der Positionstabelle steht unter dem Namen das Gesamtgewicht in Gramm und Unzen sowie ein Hinweis zur Haltedauer:
**steuerfrei**, **steuerfrei ab …** oder **teils steuerfrei, Rest ab …**. Bei Edelmetall ist ein Verkauf nach mehr als einem
Jahr Haltedauer steuerfrei. MoneyPenny zählt je Einlieferung bzw. Kauf und rechnet Verkäufe nach FIFO (älteste Stücke
zuerst). Der Hinweis ist eine Orientierung und keine Steuerberatung; trage das Datum deshalb so ein, wie du es
nachweisen kannst.

### Freistellungsauftrag

Je Jahr trägst du den Betrag deines Freistellungsauftrags ein. MoneyPenny zeigt, wie viel davon laut Abrechnungen schon
verbraucht ist und wie viel verbleibt.

## 10. Auswertungen

Oben wählst du den **Zeitraum** und die **Konten**, die einbezogen werden (z. B. ohne archivierte gemeinsame Konten).
Umbuchungen zählen nie als Einnahme oder Ausgabe. Die Auswertungen sind in Reiter gegliedert:

| Reiter | Inhalt |
|---|---|
| Einnahmen & Ausgaben | Summen, Überschuss, Sparquote und Anlagequote (siehe unten), Fixkosten-Anteil, Ø Ausgaben pro Monat, Diagramme pro Monat, größte Empfänger und Einnahmequellen. Die Kachel **Fixkosten**, die Zeile „variabel“ und die Säulen im Diagramm „Fixkosten und variable Kosten“ sind klickbar |
| Kategorien | Verteilung auf Kategorien mit Vergleich zum Vorjahreszeitraum; ein Klick auf eine Kategorie (in der Liste oder im Ring) wählt sie aus: Mit Pfeil zeigt der Ring ihre Unterkategorien, ohne bleibt er auf der Ebene und hebt sie hervor, **Kategorien im Verlauf** zeigt dann nur sie. Ein erneuter Klick hebt die Auswahl auf. Zu den Buchungen führt das Listen-Symbol. Beim Wechsel von Zeitraum oder Konten bleibt die gewählte Unterkategorie offen. Darunter zeigt **Kategorien im Verlauf** die Beträge je Zeitabschnitt als gestapelte Säulen (siehe unten) |
| Vermögen | Vermögensentwicklung im Zeitraum, Aufteilung am Ende des Zeitraums und eine Sparziel-Prognose |
| Depots | Depotwert und Einstand, Kursentwicklung (mit zeitgewichteter Rendite), woraus sich der Depotwert zusammensetzt (siehe [Depotwert als Diagramm](#depotwert-als-diagramm)), Dividenden je Jahr und eine Prognose für die nächsten 12 Monate |
| Budgets | Monatsrahmen je Ausgabenkategorie, wie viel davon ausgegeben ist, und ob das Tempo passt (Ampel) |
| Abos & Verträge | automatisch erkannte regelmäßige Zahlungen, Sparraten und Abbuchungen der nächsten 14 Tage |
| Steuern | Jahresübersicht für die Steuererklärung: steuerrelevante Kategorien, Kapitalerträge, Freistellungsauftrag, Edelmetall-Verkäufe |
| Tags | Ausgaben, Einnahmen und Anzahl der Buchungen je Tag; ein Klick auf einen Tag zeigt seine Buchungen |
| Geldfluss | Woher das Geld kommt und wohin es fließt – als Diagramm mit Bändern (siehe [Geldfluss](#geldfluss)) |

![Auswertungen › Einnahmen & Ausgaben](images/auswertungen-einnahmen-ausgaben.png)

Gut zu wissen:

- **Vormerkungen** zählen mit. Ein Hinweis oben nennt ihre Anzahl und Summe im Zeitraum, **Buchungen anzeigen** führt zu
  ihnen – weicht der Bankbetrag später ab, ändern sich die Zahlen noch.
- **Sparquote und Anlagequote:** Die Kachel **Überschuss** nennt die Sparquote (Überschuss ÷ Einnahmen) und darunter, wie viel
  davon tatsächlich **angelegt** wurde: Umbuchungen auf Tagesgeld-, Festgeld-, Spar-, Bauspar- und VL-Konten abzüglich
  Entnahmen, dazu Wertpapierkäufe abzüglich Verkäufe – geteilt durch die Einnahmen. Der Tooltip rechnet vor, zeigt je
  Anlagekonto und Depot den Betrag und was auf den Konten geblieben ist. Gezählt wird von den gewählten Konten aus;
  Umschichtungen zwischen Anlagekonten und nicht verknüpfte Umbuchungen zählen nicht (der Tooltip nennt deren Summe).
- **Erstattungen** mindern die Ausgaben ihrer Kategorie. Übersteigen sie die Ausgaben, wird die Kategorie als
  Erstattung gekennzeichnet.
- Ein Hinweis zeigt, wie viel an **Umbuchungen und Wertpapierhandel** im Zeitraum nicht mitgezählt wurde – mit Link zu
  den Buchungen. Bei unverknüpften Umbuchungen hilft **Prüfen und verknüpfen …**.
- **Vergleich mit dem Vorjahr:** In **Kategorien** zeigt jede Zeile links vom Betrag die Veränderung zum Vorjahreszeitraum,
  z. B. „▲ 12 %“ (bei Ausgaben ist weniger gut, bei Einnahmen mehr). „neu“ steht bei Kategorien ohne Vorjahresbetrag; der
  Tooltip nennt Vorjahresbetrag und Differenz. Reichen die Buchungen nicht bis zum Beginn des Vorjahreszeitraums zurück,
  gibt es keinen Vergleich – er wäre verzerrt.
- **Kategorien im Verlauf:** Die Karte unter Ring und Liste zeigt je Zeitabschnitt eine Säule, darin je Kategorie ein
  Segment. Rechts wählst du die Einteilung (Tag bis Jahr, wie bei Einnahmen & Ausgaben) und eine Kategorie: **Alle
  Kategorien** zeigt die Hauptkategorien, eine Kategorie mit Unterkategorien zeigt diese, eine einzelne Kategorie nur ihren
  eigenen Verlauf. Die Wahl stellt auch das Ringdiagramm auf diese Ebene, umgekehrt folgt die Auswahl einem Klick in Ring
  oder Liste und den Brotkrumen. Die acht größten Kategorien des Zeitraums bekommen ein eigenes Segment, der Rest steht grau unter
  **Weitere** – der Tooltip nennt, welche Kategorien darin stecken. Der Tooltip zeigt außerdem die Summe des Abschnitts; sie
  entspricht dem Ring für genau diesen Abschnitt. Ein Klick auf ein Segment wählt diese Kategorie aus (ein erneuter
  Klick hebt die Auswahl auf), ein Klick auf einen Eintrag der Legende blendet die Kategorie aus und wieder ein. Mehr erstattet als
  ausgegeben erscheint unter der Nulllinie. Zukünftige Monate des Zeitraums bleiben weg.
- **Budgets** legst du über **Neues Budget** an: Kategorie, Betrag pro Monat, gilt ab Monat (und optional bis).
  Unterkategorien zählen mit. Für eine Erhöhung ab einem bestimmten Monat legst du ein neues Budget an – es ersetzt
  das ältere ab dann.
- **Budget-Ampel:** Rot heißt überschritten, gelb heißt schneller ausgegeben, als der Zeitraum vergeht (z. B. 60 % des
  Budgets nach 40 % des Monats), grün heißt im Rahmen. Der Text am Balken nennt Restbetrag und Fortschritt; bei
  abgeschlossenen Zeiträumen zählt nur, ob das Budget überschritten ist.
- **Abos & Verträge** werden erkannt, wenn mindestens drei Zahlungen an dieselbe Gegenpartei auf demselben Konto mit
  ähnlichem Betrag und regelmäßigem Abstand vorliegen. Für Jahresbeiträge den Zeitraum **Letzte 3 Jahre** wählen.
  **Sparraten** stehen in einem eigenen Abschnitt mit eigener Monatssumme und zählen nicht zu den regelmäßigen Ausgaben:
  regelmäßige Umbuchungen von einem gewählten Girokonto auf ein anderes eigenes Konto (z. B. aufs Tagesgeld) und
  Wertpapier-Sparpläne. Umbuchungen zwischen zwei gewählten Girokonten sind keine Sparrate.
- Fast überall führt **Buchungen anzeigen** zu den Buchungen hinter einer Zahl.
- **Einteilung der Zeitachse:** Über den Diagrammen von **Einnahmen & Ausgaben** wählst du Tag, Woche (ab Montag), Monat,
  Quartal, Halbjahr oder Jahr – für beide Diagramme. Angeschnittene Abschnitte am Rand des Zeitraums zählen nur die Tage im
  Zeitraum; ein Klick auf eine Fixkosten-Säule zeigt genau diesen Abschnitt.
- **Klick auf Fixkosten:** Ein Klick auf die Kachel **Fixkosten** öffnet die Buchungen des Zeitraums, ein Klick auf eine
  orange oder blaue Säule die Fixkosten bzw. variablen Kosten dieses Monats. Das ist nur eine Abkürzung: Auf der
  Buchungsseite steht danach im Suchfeld `kosten:fix` bzw. `kosten:var` samt Zeitraum, beides lässt sich ändern oder von
  Hand eintippen. Bei mehreren gewählten Konten zeigt die Buchungsseite alle Konten.
- **Tags:** Eine Buchung mit mehreren Tags zählt bei jedem Tag voll – die Summen aller Tags ergeben deshalb nicht die
  Gesamtausgaben. Der Klick auf einen Tag sucht `t:=Tag` im gewählten Zeitraum.

### Die Reiter im Bild

![Auswertungen › Kategorien](images/auswertungen-kategorien.png)

![Auswertungen › Vermögen](images/auswertungen-vermoegen.png)

![Auswertungen › Depots](images/auswertungen-depots.png)

![Auswertungen › Budgets](images/auswertungen-budgets.png)

![Der Dialog „Neues Budget“](images/dialog-budget.png)

![Auswertungen › Abos & Verträge](images/auswertungen-abos.png)

![Auswertungen › Tags](images/auswertungen-tags.png)

### Sparziel

Im Reiter **Vermögen** rechnet die Karte **Sparziel**, wann du einen Betrag erreichst. Du gibst das **Sparziel** ein; die
**Sparrate pro Monat** ist mit dem durchschnittlichen Überschuss (Einnahmen minus Ausgaben) der letzten bis zu 12
abgeschlossenen Monate vorbelegt und lässt sich ändern. Optional trägst du eine **Rendite pro Jahr** ein (Standard 0 %).
Startpunkt ist dein Nettovermögen am Ende des gewählten Zeitraums. Das Ergebnis lautet zum Beispiel „Du erreichst
50.000,00 € voraussichtlich im März 2031“. Die Annahmen stehen darunter: gleichbleibende Sparrate und Rendite, ohne
Steuern und Inflation – eine Prognose, keine Zusage. Die Eingaben werden nicht gespeichert.

### Depotwert als Diagramm

![Auswertungen › Depots › Woraus sich der Depotwert zusammensetzt](images/auswertungen-depots-zusammensetzung.png)

Im Reiter **Depots** zeigt die Karte **Woraus sich der Depotwert zusammensetzt** den Zeitraum als Sankey-Diagramm, je
Depot ein Knoten (bei „Alle Depots“ mehrere):

| Seite | Bänder |
|---|---|
| links (hinein) | **Depotwert am Anfang**, **Sparplan** und **Käufe** (samt Gebühren und Steuern), Einlieferungen, **Dividenden** brutto, vom Konto bezahlte Depotgebühren und Steuern, **Kursgewinn** |
| rechts (hinaus) | **Gebühren**, **Steuern**, **Verkaufserlöse** (netto), Auslieferungen, **Dividenden ausgezahlt** (netto aufs Verrechnungskonto), **Kursverlust**, **Depotwert am Ende** |

Gerechnet wird brutto, damit Gebühren und Steuern als eigene Bänder sichtbar sind. Der Kursgewinn oder -verlust ist der
Rest: Depotwert am Ende − am Anfang − Kurswert der Käufe + Kurswert der Verkäufe – realisiert und unrealisiert zusammen.
Je Depot gilt Zufluss = Abfluss. Positionen ohne Kurs zählen mit ihrem Einstand; ein Hinweis nennt sie, weil ihre
Kaufnebenkosten dann als Kursgewinn erscheinen. Zoom und Verschieben wie im [Geldfluss](#geldfluss).

Mit **− / +** („Ebenen n/3“) zerlegst du den Depotwert am Ende weiter: Ebene 2 nach Art (Aktien, ETFs, Fonds, Anleihen,
ETCs; Edelmetalle getrennt nach Gold und Silber), Ebene 3 dahinter nach Position. Hält ein Wertpapier in mehreren Depots
Bestand, steht es einmal da. Viele kleine Positionen fasst das Diagramm zu **Sonstige** zusammen, der Tooltip nennt sie. Die
Wahl bleibt gespeichert.

### Geldfluss

![Auswertungen › Geldfluss](images/auswertungen-geldfluss.png)

Der Reiter **Geldfluss** zeigt den gewählten Zeitraum als Sankey-Diagramm: Die Breite eines Bands ist der Betrag.

| Spalte | Inhalt |
|---|---|
| links | **Anfangssaldo** (Stand vor Beginn des Zeitraums), **Einnahmen** je Kategorie, Zuflüsse aus Umbuchungen („← Girokonto“) und Wertpapierverkäufen |
| Mitte | deine **Konten** in ihrer Farbe |
| rechts | **Ausgaben** nach Hauptkategorie, daneben je weitere Ebene eine Spalte mit den Unterkategorien; Umbuchungen auf andere Konten („→ Tagesgeld“), Wertpapierkäufe und der **Endbestand** |

Je Konto gilt Anfangssaldo + Zufluss = Abfluss + Endbestand. Erstattungen werden mit den Ausgaben ihrer Kategorie verrechnet;
überwiegen sie, steht die Kategorie links. Kleine Kategorien sind zu **Sonstige** zusammengefasst – der Tooltip nennt sie.
Ein Hinweis erscheint, wenn ein Konto einen negativen Saldo hat (Kreditkarte, Kredit – dann sind nur seine Bewegungen
dargestellt) oder seine Bewegungen nicht zum Saldo passen.

- **Nur Bewegungen** blendet Anfangssaldo und Endbestand aus. Große Guthaben, etwa auf dem Tagesgeld, machen die Ausgaben
  sonst zu dünnen Bändern.
- **− / +** (z. B. „Ebenen 2/3“) legen fest, wie viele Ebenen des Ausgabenbaums zu sehen sind – bei 1 nur die
  Hauptkategorien. Ausgeblendete Unterkategorien stecken weiter im Betrag ihrer Elternkategorie. Die letzte Ebene („mit
  Gegenseiten“) zeigt hinter jeder Kategorie, an wen das Geld ging: die fünf größten Gegenseiten, der Rest unter **Weitere**
  (der Tooltip nennt sie). Schreibweisen wie „REWE Markt“ und „rewe markt“ zählen zusammen. Mit nur der Kreditkarte in der
  Kontenauswahl ergibt das z. B. Kreditkarte → Kategorien → Händler. Die Wahl bleibt gespeichert.
- **Zoom:** **Strg + Mausrad** über dem Diagramm vergrößert um den Mauszeiger (das Mausrad allein scrollt die Seite); kleine Knoten bekommen dann ihre Beschriftung. Ziehen
  verschiebt den Ausschnitt, Doppelklick oder **Zoom zurücksetzen** zeigt wieder alles.
- Tooltips nennen Betrag und Anteil, z. B. bei „Girokonto → Wohnen“: Betrag 900,00 €, Anteil an Girokonto 28 %.
- Kontenauswahl und Zeitraum gelten wie in den anderen Reitern; ein Zeitraum, der in der Zukunft endet, reicht bis heute.

### Steuern

![Auswertungen › Steuern](images/auswertungen-steuern.png)

Der Reiter **Steuern** fasst ein Kalenderjahr für die Steuererklärung zusammen. Das **Steuerjahr** wählst du im Reiter
selbst; Zeitraum und Kontenauswahl oben gelten hier nicht. Es zählen alle Konten, auch archivierte.

| Bereich | Inhalt |
|---|---|
| Steuerrelevante Kategorien | Summe je Kategorie, die du unter **Kategorien** als steuerrelevant markiert hast; Erstattungen mindern sie. Ein Klick zeigt die Buchungen |
| Kapitalerträge | Dividenden (brutto), Zinsen (Kategorie „Zinsen“), Veräußerungsgewinne, Vorabpauschale, Summe und einbehaltene Steuern abzüglich Erstattungen. Die Veräußerungsgewinne rechnet MoneyPenny nach Durchschnittseinstand; die Bank rechnet nach FIFO, ihre Zahl kann abweichen |
| Freistellungsauftrag | je Bank: Betrag, laut Abrechnungen verbraucht, verbleibend |
| Edelmetall-Verkäufe | Verkäufe von physischem Gold und Silber mit dem steuerpflichtigen Anteil (Stücke, die höchstens ein Jahr gehalten wurden; FIFO) und dessen Gewinn. Edelmetall zählt nicht zu den Kapitalerträgen |

**Als CSV speichern** schreibt die Übersicht als Datei für Excel (Semikolon, Dezimalkomma). Alle Angaben sind eine
Orientierung und keine Steuerberatung; maßgeblich sind die Steuerbescheinigungen der Banken und deine Belege.

## 11. Meldungen

Die Seite **Meldungen** listet alle Hinweise seit dem Start, die neueste zuerst. Die Markierung an der Glocke zeigt
ungelesene Meldungen. **Verlauf leeren** entfernt die Liste.

## 12. Einstellungen, Sicherheit und Backup

![Die Einstellungen](images/einstellungen.png)

### Darstellung

**Farbschema:** hell, dunkel oder wie Windows.

**Altersvorsorge im Nettovermögen:** Direktversicherung, Riester und Kapitallebensversicherung zählen auf der Übersicht im
Nettovermögen mit (Standard). Ausgeschaltet zählen sie dort nicht mit, die Kachel nennt sie als „Altersvorsorge (nicht
enthalten)“. Die Auswertungen zeigen sie immer als eigene Gruppe.

### Datensicherung

| Aktion | Wirkung |
|---|---|
| Backup speichern … | sichert alle Daten verschlüsselt in eine Datei (`.mpbak`) – z. B. auf einen USB-Stick |
| Backup einspielen … | ersetzt die aktuellen Daten durch ein Backup; der jetzige Stand wird vorher gesichert. Abgefragt wird das Passwort, das beim Erstellen des Backups galt |
| Speicherort der Datenbank → Im Explorer zeigen | öffnet den Datenordner |

Vor jedem Update mit Datenbankänderung legt MoneyPenny selbst eine Sicherung im Datenordner an. Erscheint **Backup
empfohlen**, ist das letzte Backup älter als 30 Tage oder es gibt noch keins.

Unter **Speicherort der Datenbank** steht auch ihre Größe und wie viel davon auf Bon-Bilder entfällt. Die Bilder liegen
verschlüsselt in der Datenbank und sind in jedem Backup enthalten; Fotos werden dafür auf 2500 Pixel verkleinert.

### Bon-Ordner

Unter **Bon-Ordner überwachen** wählst du einen Ordner, in den z. B. dein Handy Bon-Fotos legt (etwa einen OneDrive-Ordner
„Kassenbons“). MoneyPenny prüft ihn beim Start und während es läuft; neue Fotos und PDFs meldet die Glocke („3 neue
Kassenbons“) und eine Karte auf der Übersicht. **Prüfen** öffnet die Bons nacheinander im Bon-Dialog; **Abbrechen** beendet
die Reihe, die übrigen bleiben offen. **Kein Kassenbon – ignorieren** sorgt dafür, dass eine Datei nicht wieder angeboten wird.

MoneyPenny erkennt Dateien am Inhalt: Ein übernommener oder ignorierter Bon kommt nicht wieder, auch nicht umbenannt oder
erneut hochgeladen. Im Ordner wird nichts verschoben oder gelöscht, Unterordner zählen nicht. Ein Cloud-Ordner liegt auch
beim Cloud-Anbieter – in MoneyPenny ist der Bon danach verschlüsselt.

### Kassenbon-Formate

Ein Format sagt, woran MoneyPenny einen Händler auf dem Bon erkennt und welche Wörter Summe, Rabatt, Pfand und Nebenzeilen
kennzeichnen. Unter **Kassenbon-Formate** stehen deine eigenen Formate und darunter die mitgelieferten (Lidl, Aldi, Edeka).

| Feld | Bedeutung |
|---|---|
| Name | Name des Formats, zugleich der Händlername im Bon-Dialog |
| Erkennungswörter | Wörter, die nur auf Bons dieses Händlers stehen – Name im Kopf, Fußzeile oder Webadresse. Eines genügt |
| Summe | Wörter der Zeile mit dem zu zahlenden Betrag, z. B. „zu zahlen“. **Ersetzen** die Standardwörter – nützlich, wenn „Summe“ auch in der MwSt-Tabelle steht |
| Rabatt, Pfand, Nebenzeilen | **ergänzen** die Standardwörter, die unter jedem Feld stehen. Nebenzeilen sind Zeilen mit Betrag, die keine Ware sind (z. B. Bonuspunkte) |

Mehrere Wörter trennst du mit Komma. Verglichen wird ohne Groß-/Kleinschreibung, Umlaute und Satzzeichen, immer als ganze
Wörter. Eigene Formate haben Vorrang vor den mitgelieferten: Mitgelieferte lassen sich nicht ändern, aber **kopieren und
anpassen** – die Kopie mit demselben Erkennungswort gilt dann statt des Originals. Verbesserungen an den mitgelieferten
Formaten kommen mit jedem Update.

Am schnellsten geht es aus dem Bon-Dialog: **Format anlegen …** belegt Name und Erkennungswort mit dem erkannten Händler vor,
**Format anpassen …** öffnet das verwendete Format (ein mitgeliefertes als Kopie). Nach dem Speichern liest MoneyPenny den Bon
mit dem Format neu ein – Änderungen, die du vorher im Dialog gemacht hast, gehen dabei verloren. Gespeicherte Bons bleiben, wie
sie sind; ein Format gilt für neu eingelesene.

### Sicherheit

| Einstellung | Wirkung |
|---|---|
| Mit Windows Hello entsperren | Anmeldung per Fingerabdruck, Gesicht oder PIN statt Passwort |
| Automatisch sperren | sperrt MoneyPenny nach 5, 15 oder 30 Minuten ohne Eingabe – und immer, wenn Windows gesperrt wird |
| Auffällige Buchungen beim Import | ab welchem Betrag eine Ausgabe ohne Vergleichswerte nach dem Import als ungewöhnlich hoch gemeldet wird (250 bis 5.000 €, Standard 500 €) |
| Kurse online abrufen | erlaubt den Kursabruf bei Lang & Schwarz. Übertragen werden nur die ISINs deiner Wertpapiere – keine Stückzahlen, Beträge oder Kontodaten |
| Beim Start nach Updates suchen | erlaubt MoneyPenny, beim Start bei GitHub nach einer neuen Version zu fragen (siehe [Updates](#updates)) |
| Passwort ändern | aktuelles und zweimal das neue Passwort eingeben |

### Updates

MoneyPenny kann beim Start nachsehen, ob es eine neue Version gibt. Beim ersten Start fragt es einmal in der Glocke
**Nach Updates suchen?** – mit **Erlauben** schaltest du die Suche ein, ohne Antwort bleibt sie aus. Später änderst du das
unter **Sicherheit → Beim Start nach Updates suchen**.

- Gefragt wird höchstens einmal am Tag bei GitHub. Übertragen werden nur die Anfrage und die Programmversion, **keine deiner
  Daten**. Ohne Internet passiert nichts – es gibt keine Fehlermeldung.
- Eine neue Version meldet die Glocke einmal: **Neue Version 0.6.0**. **Herunterladen** öffnet die Release-Seite im Browser.
- **Nach Updates suchen** ganz unten in den Einstellungen fragt sofort nach – auch wenn die Suche beim Start aus ist – und
  meldet auch, wenn MoneyPenny aktuell ist.

**Update installieren:** Auf der Release-Seite die `MoneyPenny-<Version>-Setup.exe` laden und starten; sie installiert über
die vorhandene Version. Die Daten bleiben erhalten – ändert sich mit dem Update die Datenbank, legt MoneyPenny vorher selbst
eine Sicherung an. Windows SmartScreen warnt, weil das Programm nicht signiert ist: **Weitere Informationen › Trotzdem
ausführen**. MoneyPenny installiert nie selbst etwas.

### Banken

Unter **Banken** pflegst du die Liste der Banken (Name, BIC, Farbe), die beim Anlegen von Konten und Depots zur Auswahl
stehen.

### Diagnose

MoneyPenny schreibt ein Tagesprotokoll (Start, Importe, Saldenabgleich, Meldungen, Fehler) – ohne Empfänger und
Verwendungszwecke, IBANs gekürzt, 30 Tage aufbewahrt. Bei Problemen hilft **Heutiges Protokoll kopieren**.

## 13. Typische Abläufe

### Einrichten

1. Unter **Konten** alle Konten anlegen, möglichst mit IBAN.
2. Unter **Kategorien** die vorhandenen Kategorien prüfen und bei Bedarf ergänzen; Fixkosten markieren.
3. Unter **Depots** ein Depot mit Verrechnungskonto anlegen und die ING-Belege hineinziehen.

### Monatlich: Kontoauszüge übernehmen

1. Im Online-Banking den Umsatz-Export (CSV) ab dem Datum **Bisher importiert bis** herunterladen.
2. Die Datei auf die Seite **Import** ziehen, Konto und Vorschau prüfen, **importieren**.
3. Auf der Übersicht **Jetzt zuordnen** wählen und die übrigen Buchungen kategorisieren. Wiederkehrende Empfänger per
   Rechtsklick **Regel aus dieser Buchung …** dauerhaft zuordnen.
4. **Werkzeuge → Umbuchungen finden** ausführen, wenn Geld zwischen eigenen Konten floss.
5. Gelegentlich **Saldo mit Kontoauszug abgleichen**.

### Ausgaben verstehen

1. **Auswertungen → Kategorien**, Zeitraum z. B. **Letzte 12 Monate**.
2. Auf eine Kategorie klicken, bis die Buchungen erscheinen.
3. Über den Verlauf oben zurück zur Auswertung – der Zeitraum ist noch eingestellt.

### Regelmäßig sichern

**Einstellungen → Backup speichern …** auf einen externen Datenträger.

## 14. Häufige Fragen

| Frage | Antwort |
|---|---|
| Wo liegen meine Daten? | In `%LOCALAPPDATA%\MoneyPenny\moneypenny.db`, verschlüsselt. Updates und Deinstallation lassen sie unangetastet. |
| Ich habe eine Datei doppelt importiert. | Dubletten werden erkannt und nicht erneut übernommen. Ging doch etwas schief: **Import → Bisherige Importe → Rückgängig**. |
| Wo finde ich die Zahlen für die Steuererklärung? | **Auswertungen → Steuern**, Steuerjahr wählen. Kategorien wie Handwerker oder Spenden vorher unter **Kategorien** als steuerrelevant markieren. |
| Warum fehlt die zeitgewichtete Rendite? | Sie braucht für jede gehaltene Position an jedem Bewertungstag einen höchstens 10 Tage alten Kurs. **Wertpapiere & Kurse → Kurshistorie laden** füllt Lücken; bei nur von Hand erfassten Kursen bleibt sie oft aus. |
| Wie sehe ich die Buchungen hinter den Fixkosten? | In **Auswertungen → Einnahmen & Ausgaben** auf die Kachel **Fixkosten** oder eine Säule klicken. Von Hand: im Suchfeld der Buchungen `kosten:fix` eingeben. |
| Wie finde ich alle Buchungen zu einem Tag? | `t:=Urlaub` im Suchfeld, oder **Auswertungen → Tags** und auf den Tag klicken. |
| Wie setze ich bei vielen Buchungen denselben Tag? | Buchungen markieren (Strg/Umschalt), **Bearbeiten**, Tag eintragen oder anklicken und speichern. Vorhandene Tags bleiben erhalten. |
| Warum fehlen Buchungen in den Auswertungen? | Buchungen ohne Kategorie zählen nicht. Auf der Übersicht **Jetzt zuordnen** wählen. Umbuchungen und Wertpapierkäufe zählen bewusst nicht als Ausgaben. |
| Der Kontostand stimmt nicht. | **Konten → Saldo mit Kontoauszug abgleichen** zeigt die Differenz; prüfe Anfangssaldo und Anfangsdatum des Kontos. |
| Der Kassenbon wurde schlecht erkannt. | Im Bon-Dialog Zeilen korrigieren, fehlende mit **Position hinzufügen** ergänzen. Für die nächsten Bons: flach und hell fotografieren oder eine Scanner-App mit PDF und hoher Auflösung nutzen (siehe [Kassenbons](#kassenbons)). |
| Ein Händler wird nicht erkannt, oder Summe bzw. Rabatte stimmen bei seinen Bons nie. | Im Bon-Dialog **Format anlegen …** wählen, ein Erkennungswort vom Bon eintragen (z. B. die Webadresse aus der Fußzeile) und bei Bedarf die Wörter für Summe, Rabatt oder Nebenzeilen. Der Bon wird danach neu gelesen (siehe [Kassenbon-Formate](#kassenbon-formate)). |
| Ein Rabatt steht als eigener Artikel da – oder eine Ware als Rabatt. | In der Zeile das **Etikett-Symbol** anklicken; es schaltet zwischen Artikel und Rabatt um. Ein Rabatt zählt zur Kategorie der Position darüber. |
| Im Artikelnamen steht „1,99 € x 3“. | Bons aus älteren Versionen: in **Artikel** den Artikel umbenennen (dort, nicht im Bon-Dialog – ein neuer Name im Bon-Dialog legt einen neuen Artikel an), dann über das Stift-Symbol in der Bonliste den Bon öffnen und Menge und Einzelpreis eintragen. |
| Derselbe Artikel taucht unter mehreren Namen auf. | In **Artikel** zuerst **Mögliche Doppelte …** ansehen – dort stehen Paare mit ähnlichem Bontext beim selben Händler. Sonst die Einträge markieren (Strg-Klick, oder suchen und Strg+A) und **Zusammenführen …** wählen. Der verbleibende Artikel erkennt die anderen Bontexte künftig mit, neue Bons legen also keinen weiteren Eintrag an. Sind es verschiedene Produkte, die nur zusammen ausgewertet werden sollen, stattdessen **Kategorie zuordnen …**. |
| Der Bon-Dialog findet keine passende Buchung. | Gesucht wird nach gleichem Betrag, bis 5 Tage nach dem Kaufdatum (beim selben Händler auch bis 45 Tage davor). Stimmt das Kaufdatum? Ist der Kontoauszug noch nicht importiert, **als Vormerkung anlegen** – der Import bucht sie dann. |
| Wie lege ich einen Sparbrief oder ein Festgeld an? | Als Konto vom Typ **Festgeld** mit Zinssatz, Fälligkeit und der IBAN aus dem Vertrag; Anfangssaldo 0 und Anfangsdatum am Tag der Einzahlung (Wertstellung) oder früher. Die Umbuchung vom Girokonto oder Extra-Konto erkennt der Import an der IBAN und legt die Gegenbuchung an (siehe [Umbuchungen](#umbuchungen)). Zinsen bucht MoneyPenny nicht automatisch – sie als Buchung mit der Kategorie „Zinsen“ erfassen. |
| Der Kontostand weicht vom Online-Banking ab. | Gibt es [Vormerkungen](#vormerkungen), enthält der Kontostand sie schon, die Bank noch nicht – die Differenz steht als „davon vorgemerkt“ darunter. Mit dem Import der Bankbuchung verschwindet sie. |
| Eine Vormerkung wurde beim Import nicht gebucht. | Betrag oder Datum lagen außerhalb der Toleranz, oder der Empfänger heißt bei der Bank ganz anders – dann fehlt in der Vorschau der Haken „Bucht Vormerkung“. Bei „Bucht vermutlich Vormerkung“ (Bank buchte erst nach 10 Tagen) muss der Haken von Hand gesetzt werden. Hängt ein Kassenbon an der Vormerkung: den Bon öffnen und unter **Übernehmen als** die Bankbuchung wählen – die Vormerkung wird dabei gelöscht, der Bon bleibt. Sonst die Vormerkung von Hand löschen oder **Vorgemerkt** ausschalten. |
| Wie erfasse ich Gold oder Silber ohne ISIN? | Siehe [Edelmetalle und ETCs](#edelmetalle-und-etcs): Typ **Edelmetall** mit Metall und Feingewicht, Zugang per **Einlieferung**. |
| Umlaute sehen kaputt aus (�). | **Umlaute reparieren …** auf der Import- oder Buchungsseite. |
| Eine Regel greift nicht. | Regeln wirken nur auf Buchungen **ohne** Kategorie, und die erste passende Regel von oben gewinnt. |
| Warum gibt es für eine Buchung keinen Kategorie-Vorschlag? | Nötig sind mindestens 2 frühere Buchungen mit derselben Gegenseite (bzw. demselben Händler) und mindestens 90 % davon in einer Kategorie. Umbuchungen, Wertpapiere und aufgeteilte Buchungen bekommen grundsätzlich keinen Vorschlag (siehe [Kategorie-Vorschlag](#kategorie-vorschlag-aus-dem-verlauf)). |
| Ich habe mein Passwort vergessen. | Ohne Passwort lassen sich die Daten nicht entschlüsseln. Windows Hello funktioniert nur, wenn es vorher eingerichtet wurde. |

## 15. Vorführversion auf dem USB-Stick

Die Vorführversion enthält MoneyPenny mit einer **Beispiel-Datenbank** voller erfundener Daten: drei Jahre Buchungen,
Girokonto, Tagesgeld, Kreditkarte, Sparbrief und Festgeld, ein Autokredit, ein Depot mit ETFs, Aktien, Gold- und Silbermünzen
und einem Gold-ETC, Regeln und Budgets, Kassenbons mit Artikeln und Bildern, Vormerkungen und monatliche Kontoauszug-Importe.
Sie läuft direkt vom Stick, ohne Installation.

| Datei | Inhalt |
|---|---|
| `Start-Demo.cmd` | startet die Vorführversion – doppelklicken |
| `MoneyPenny.exe` | das Programm |
| `beispiel.db` | Beispiel-Datenbank |
| `Bedienungsanleitung.pdf` | diese Anleitung |

1. **`Start-Demo.cmd`** doppelklicken.
2. Passwort **`test`** eingeben.
3. Einfach ausprobieren – die Beispieldaten dürfen beliebig verändert werden. Deine eigenen Daten auf dem Rechner
   werden dabei nicht berührt.

Gute Einstiege zum Ausprobieren:

| Wo | Was es zeigt |
|---|---|
| **Auswertungen** → Geldfluss | woher das Geld kommt und wohin es fließt, mit **Nur Bewegungen**, Ebenen (− / +) und Zoom (Strg + Mausrad) |
| **Auswertungen** → Kategorien, Abos & Verträge, Steuern | Ausgaben je Kategorie, erkannte Abos, Gold- und Silberverkauf mit Haltefrist |
| **Auswertungen** → Hinweis „Umbuchungen finden“ | die Überweisung aufs Festgeld, deren Gegenbuchung noch fehlt |
| **Artikel** | Preisverlauf, z. B. beim Kaffee, und die Bons des Artikels mit Bild; **Nach Kategorie gruppieren** |
| **Buchungen** | `vorgemerkt:ja`, `bon:ja`, **Nur unkategorisiert**; die Glocke meldet eine überfällige Vormerkung |
| **Depots** | Positionen inkl. Edelmetall mit Feingewicht und Steuerhinweis |

## 16. Mit Claude arbeiten (MCP-Server)

Mit dem **MCP-Server** kann Claude (Claude Code oder Claude Desktop) Fragen zu deinen Finanzen beantworten, zum Beispiel
„Welche Abos laufen gerade?“ oder „Wofür habe ich im Oktober am meisten ausgegeben?“. Der Server läuft nur auf deinem
Rechner und öffnet keinen Netzwerk-Port. Er ist **optional** und standardmäßig nicht eingerichtet.

> **Wichtig:** Alles, was ein Werkzeug zurückgibt, wird an Claude gesendet und damit an die Cloud von Anthropic. Der
> Server gibt deshalb nur das Nötige weiter und maskiert persönliche Angaben (siehe unten). Er kann aber nicht
> erkennen, was *du* als privat empfindest. Nutze ihn nur, wenn du damit einverstanden bist.

### Einrichten

1. In MoneyPenny unter **Einstellungen → Sicherheit** **Windows Hello** einrichten. Ohne Hello lässt sich der Server nicht
   nutzen; ein Passwort wird nirgends abgefragt oder gespeichert.
2. Den Server veröffentlichen und in Claude eintragen (Einzelheiten im Entwickler-Abschnitt der `README.md`):

   ```powershell
   dotnet publish src/MoneyPenny.Mcp -c Release -o "$env:LOCALAPPDATA\MoneyPenny\mcp"
   claude mcp add moneypenny -- "$env:LOCALAPPDATA\MoneyPenny\mcp\MoneyPenny.Mcp.exe"
   ```

3. Eine neue Claude-Sitzung starten und eine Frage zu deinen Finanzen stellen.

Zum Entfernen: `claude mcp remove moneypenny`.

### So läuft der Zugriff ab

- Der Server startet mit jeder Claude-Sitzung, **ohne** etwas zu öffnen und ohne Rückfrage.
- Beim **ersten Werkzeugaufruf** erscheint **Windows Hello**. Bestätigst du, bleibt die Datenbank für diese Sitzung
  geöffnet, weitere Fragen brauchen keine neue Bestätigung.
- Brichst du ab, meldet das Werkzeug das, und **die nächste Frage fragt erneut**.
- Der Zugriff ist **nur lesend**: Claude kann nichts ändern, löschen, importieren oder kategorisieren.
- Die MoneyPenny-App darf dabei weiterlaufen.

### Die Werkzeuge

| Werkzeug | Was es liefert | Beispielfrage |
|---|---|---|
| `list_accounts` | Konten mit Saldo inkl. Vormerkungen, Summe der Vormerkungen und gebuchtem Saldo wie auf dem Kontoauszug, Bank, Typ, „importiert bis“ und letztem Abgleich (keine IBAN); Verträge der Altersvorsorge gekennzeichnet, mit letzter Standmitteilung und Rentenbeginn (keine Vertragsnummer) | „Welche Konten habe ich und wie hoch sind die Salden?“ |
| `list_categories` | Kategoriebaum mit Pfad, Art, Fixkosten | „Welche Kategorien gibt es?“ |
| `search_transactions` | Einzelne Buchungen (maskiert, mit Kennzeichen für Vormerkungen; auch nur Vormerkungen oder nur gebuchte), neueste zuerst, mit Summen über alle Treffer | „Zeig meine Buchungen der letzten 30 Tage.“ |
| `recurring_payments` | Erkannte Abos, Verträge, Daueraufträge und Gehälter mit Rhythmus und Monatsbetrag | „Welche Abos habe ich?“ |
| `cashflow_report` | Einnahmen und Ausgaben je Monat und Kategorie, Fixkosten, Vorjahr, größte Empfänger und Zahler | „Wofür habe ich dieses Jahr am meisten ausgegeben?“ |
| `budget_status` | Budgets des Monats: geplant, ausgegeben, Rest, Auslastung | „Wie stehe ich bei meinen Budgets?“ |
| `wealth_report` | Nettovermögen, Stände je Konto und Depot, Verlauf, Anlageklassen, Summe der Altersvorsorge (zählt hier immer mit) | „Wie hat sich mein Vermögen im letzten Jahr entwickelt?“ |
| `depot_positions` | Depots mit Positionen, Gewinn, Dividenden, Rendite (auch Edelmetalle) | „Was liegt in meinem Depot und wie viel Gewinn habe ich?“ |
| `article_spending` | Ausgaben je Artikel aus Kassenbons: Käufe, Summe (Rabatte abgezogen), erster, letzter und durchschnittlicher regulärer Preis, bei wenigen Treffern mit Preisverlauf; Händler maskiert wie Gegenseiten | „Wie hat sich der Kaffeepreis entwickelt?“ |
| `evaluate_category_suggestions` | Rückblick-Test der Kategorie-Vorschläge aus dem Verlauf: je Stufe und Schwelle vorgeschlagen, richtig, falsch, offen, davon über Zwischenhändler, Trefferquote – nur Zahlen, keine Namen | „Wie verlässlich wären Kategorie-Vorschläge aus meinem Verlauf?“ |

Ohne Zeitangabe nehmen die Werkzeuge einen sinnvollen Standard: `search_transactions` die letzten 90 Tage,
Auswertungen die letzten zwölf Monate, `budget_status` den laufenden Monat. Du kannst einen Zeitraum immer nennen
(„im Oktober“, „2025“). Listen sind begrenzt (Buchungen standardmäßig 50, höchstens 200); die angegebenen Summen gelten
trotzdem für **alle** Treffer.

### Was an Claude geht – und was nicht

| Angabe | Behandlung |
|---|---|
| Datum, Betrag, Kategorie, Kontoname | unverändert |
| Gegenseite, die eine **Firma** ist | Name bleibt sichtbar. Als Firma gilt ein Name mit Rechtsform oder Firmenwort (GmbH, AG, e.V., Stadtwerke, Sparkasse, Versicherung …) oder eine Buchung mit Buchungstext *Lastschrift* oder *Kartenzahlung* |
| Gegenseite, die **keine erkennbare Firma** ist | Pseudonym wie „Gegenseite #7“, in der ganzen Sitzung gleichbleibend. Im Zweifel gilt eine Gegenseite als Person |
| IBAN der Gegenseite | gekürzt, z. B. `DE89 **** **** **** **30 00` |
| Verwendungszweck | IBANs gekürzt, E-Mail-Adressen und Telefonnummern ersetzt, der Name einer pseudonymisierten Gegenseite ersetzt, Vertragsnummern deiner Vorsorgeverträge durch `[Vertrag]` (in jeder Schreibweise), Zahlenfolgen ab fünf Stellen durch `*` (z. B. Kundennummern) |
| Notizen zu Buchungen | werden **nie** übertragen |
| Kassenbons | Artikelnamen und Preise; Händler wie Gegenseiten (Firma mit Namen, sonst Pseudonym), lange Zahlenfolgen in Artikelnamen durch `*`. Bilder der Bons werden **nie** übertragen |
| Passwort | wird nirgends übertragen, gespeichert oder protokolliert |

Die **Suche** nach Text arbeitet nur mit dem, was Claude ohnehin sieht. Der Name einer Privatperson lässt sich damit
nicht „erraten“: Eine Suche nach „Mustermann“ findet nichts, weil der Name nirgends im sichtbaren Text steht.

### Grenzen der Maskierung

Die Maskierung ist eine Heuristik und kein Garant:

- **Dritte Personen im Verwendungszweck** („Rückzahlung Urlaub Anna“) erkennt sie nicht. Nur der Name der Gegenseite selbst
  wird ersetzt.
- **Händler ohne Rechtsform**, die weder per Lastschrift noch per Karte zahlen („Netflix“ per Überweisung), erscheinen
  als „Gegenseite #n“. Das ist die vorsichtige Richtung: Lieber ein Händler zu wenig im Klartext als eine Person zu viel.
- **Beträge, Daten und Kategorien** bleiben sichtbar. Wer sie kennt, kann daraus auf Personen schließen (etwa auf den
  Vermieter an der monatlichen Miete).
- Wertpapiere und Edelmetalle erscheinen mit Namen, ISIN und Stückzahl.

### Wenn etwas nicht klappt

| Meldung | Bedeutung und Abhilfe |
|---|---|
| „Windows Hello ist für diese Datenbank nicht eingerichtet …“ | In der App unter *Einstellungen → Sicherheit* Hello einrichten |
| „Windows Hello wurde abgebrochen.“ | Die Frage noch einmal stellen und Hello bestätigen |
| „Das in Windows Hello hinterlegte Passwort passt nicht mehr …“ | Hello in der App neu einrichten |
| „Die Datenbank ist älter als dieser MCP-Server …“ | MoneyPenny einmal starten, damit die Datenbank aktualisiert wird |
| „Die Datenbank stammt aus einer neueren MoneyPenny-Version …“ | Den MCP-Server neu veröffentlichen (siehe `README.md`) |
| „Datenbank nicht gefunden …“ | Pfad prüfen: ohne `--db` gilt die Standarddatenbank der App |

Der Server schreibt ein Protokoll nach `%LOCALAPPDATA%\MoneyPenny\logs\mcp-<Datum>.log`, ohne Passwörter und ohne
Buchungsinhalte.

## 17. Hinweise, Haftung und Lizenzen

- **Keine Beratung:** MoneyPenny ersetzt keine Steuer-, Anlage- oder Finanzberatung. Berechnungen, Auswertungen (auch der
  Reiter **Steuern**), Prognosen und Kurse können unvollständig oder falsch sein. Prüfe wichtige Werte – etwa für die
  Steuererklärung – anhand der Originalbelege und Kontoauszüge.
- **Kurse:** Kurse kommen von einer öffentlichen Quelle (Lang & Schwarz) und können verzögert sein oder fehlen.
- **Deine Daten:** Alles liegt verschlüsselt nur auf deinem Rechner. Ohne Passwort und ohne Sicherung sind die Daten nicht
  wiederherstellbar. Lege regelmäßig ein Backup an (siehe [Kapitel 12](#12-einstellungen-sicherheit-und-backup)) und
  bewahre es getrennt vom Rechner auf.
- **Gewährleistung und Haftung:** MoneyPenny wird kostenlos und „wie besehen“ zur Verfügung gestellt, ohne Gewährleistung
  (MIT-Lizenz, Datei `LICENSE`). Die Haftung richtet sich nach den gesetzlichen Vorschriften; bei unentgeltlicher Überlassung
  ist sie auf Vorsatz und grobe Fahrlässigkeit beschränkt.
- **Marken:** MoneyPenny ist ein privates Projekt ohne Verbindung zur ING oder zu Lang & Schwarz; die Namen beschreiben nur
  unterstützte Formate und Quellen.
- **Software Dritter:** MoneyPenny nutzt freie Bibliotheken, u. a. .NET, WPF UI, LiveCharts, SQLite3 Multiple Ciphers und
  PdfPig. Ihre Lizenzen stehen in `THIRD-PARTY-NOTICES.txt` neben der `MoneyPenny.exe`; unter **Einstellungen** öffnet
  **Lizenzen Dritter** die Datei.
