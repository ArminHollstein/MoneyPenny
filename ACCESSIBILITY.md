# Barrierefreiheit

MoneyPenny soll für alle gut bedienbar sein. Das Projekt wird privat entwickelt und nicht formal geprüft. Diese Seite
beschreibt ehrlich, was heute geht, wo es hakt und wie du Hürden melden kannst.

## Umgebung

| Bereich | Stand |
|---|---|
| Betriebssystem | Windows 10 und 11 (64 Bit) |
| Oberfläche | WPF mit WPF-UI (Fluent-Design), Sprache Deutsch |
| Farbmodus | Hell, Dunkel oder wie Windows (folgt Änderungen zur Laufzeit) |
| Skalierung | folgt der Windows-Anzeigeskalierung (DPI) |
| Hilfe | Bedienungsanleitung mit Bildbeschreibungen, in der App mit **F1** als PDF |

## Was unterstützt wird

- **Tastatur:** Dialoge setzen den Fokus ins erste sinnvolle Feld, **Enter** bestätigt, **Esc** bricht ab. Schaltflächen,
  Kästchen und Menüpunkte lassen sich mit **Alt + unterstrichenem Buchstaben** auslösen. Auf Seiten mit Suche steht der
  Cursor im Suchfeld, **Tab** führt in die Liste. Details in der
  [Bedienungsanleitung](docs/Bedienungsanleitung.md#tastatur).
- **Sicheres Löschen:** Bei Löschrückfragen liegt der Fokus auf **Abbrechen**.
- **Kurzinfos:** Symbol-Schaltflächen und deaktivierte Elemente erklären sich per Kurzinfo; abgeschnittene Texte zeigen
  dort den vollständigen Wert.
- **Farben:** Ausgaben und Einnahmen sind neben Rot und Grün auch am Vorzeichen des Betrags zu erkennen.
- **Anmeldung:** wahlweise per Windows Hello (Gesicht, Fingerabdruck, PIN) statt Passworteingabe.

## Bekannte Grenzen

| Bereich | Einschränkung |
|---|---|
| Screenreader | Standard-Steuerelemente werden von Narrator und NVDA erkannt, viele Symbol-Schaltflächen haben aber noch keinen zugänglichen Namen (`AutomationProperties.Name`). Nicht systematisch getestet. |
| Diagramme | Ring-, Säulen-, Linien- und Sankey-Diagramme (LiveCharts2, eigene Zeichnung) sind für Screenreader nicht lesbar und nur mit der Maus erkundbar. Die Werte stehen meist zusätzlich in Listen oder Tabellen daneben. |
| Kategoriefarben | Kategorien werden in Diagrammen vor allem über Farbe unterschieden; die Legende nennt die Namen. |
| Hoher Kontrast | Die Kontrastdesigns von Windows werden nicht eigens unterstützt. |
| Kassenbon-Bild | Das Bild eines Bons hat keine Textalternative; die erkannten Positionen stehen daneben als Liste. |

## Hürden melden

Wenn dich etwas an der Bedienung hindert, freue ich mich über ein [Issue](../../issues/new/choose) – gern mit Angabe des
Hilfsmittels (z. B. Screenreader, Vergrößerung, nur Tastatur) und der Stelle in der App. Bitte keine echten Bank- oder
Kontodaten einfügen. Meldungen zur Barrierefreiheit behandle ich bevorzugt.
