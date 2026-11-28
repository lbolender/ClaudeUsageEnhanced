# Design-Briefing: Claude-Usage-Widget

## Aufgabe

Gestalte die Detailansicht eines kleinen Windows-11-Widgets neu, das die verbleibenden Claude-Nutzungslimits zeigt. Liefere 3–4 deutlich unterschiedliche Varianten zur Auswahl, jeweils in Dunkel und Hell.

## Was das Widget ist

Eine Erweiterung für die PowerToys Command Palette. In der Dock-Leiste stehen drei kleine Werte; ein Klick öffnet ein Flyout mit den Details. Dieses Flyout ist der Gegenstand des Redesigns.

Referenzen in `docs/design/referenzen/`:

| Datei | Inhalt |
|---|---|
| `aktuell.png` | Ist-Zustand des Flyouts |
| `speicher.png` | Vorbild: Speicher-Widget von Windows |
| `wetter.png` | Vorbild: Wetter-Widget von Windows |

Der Code der Seite steht in `ClaudeUsage/Pages/UsagePage.cs`, die Datenfelder in `ClaudeUsage/UsageClient.cs`.

## Problem heute

Balken aus Textzeichen, keine Karten, keine Hierarchie, viel leere Fläche rechts, und der wichtigste Wert (Prozent übrig) ist kleiner Fließtext.

## Ziel

Das Flyout soll wirken wie ein von Microsoft mitgeliefertes Widget (Fluent, Windows 11) und erst in zweiter Linie nach Claude aussehen.

Claude zeigt sich über wenige gezielte Akzente: die Markenfarbe Orange/Koralle (ca. `#D97757`) für Balkenfüllung oder Warnzustand und das Claude-Symbol. Keine Serifenschrift, kein cremefarbener Hintergrund. Fläche, Schrift (Segoe UI Variable) und Kartenstil kommen von Windows.

## Inhalte

Alle müssen vorkommen:

1. Die Limits, jeweils mit „% übrig" und Reset-Zeitpunkt:
   - Session (5 h), Reset als Uhrzeit, z. B. „19:10"
   - Woche (alle Modelle), Reset als Wochentag + Uhrzeit, z. B. „Do 09:00"
   - Woche je Modell (z. B. „Fable"): 0 bis 2 solche Einträge, je nach Tarif. Das Layout muss mit 2, 3 und 4 Limits funktionieren.
2. Tarif, z. B. „Team · Premium seat" oder „Max 5×" (kann fehlen)
3. „Zuletzt aktualisiert 14:46"

Beispielwerte: Session 84 % übrig, Woche 54 %, Fable 27 %.

## Zustände

Bitte je Variante zeigen:

- **Normal**
- **Knapp:** ein Limit unter 20 % übrig. Muss auf einen Blick auffallen.
- **Veraltet:** Daten von früher plus kurzer Grund (z. B. „offline", „Rate-Limit, nächster Versuch 15:02")
- **Fehler ohne Daten:** nur eine Meldung mit Handlungshinweis (z. B. „Anmeldung abgelaufen. Claude Code einmal öffnen.")
- **Reset-Zeit unbekannt:** „—" an Stelle der Zeit

## Feste technische Grenzen

Bitte einhalten, sonst ist der Entwurf nicht baubar.

- **Fläche:** Inhalt ca. 770 × 330 px, alles ohne Scrollen sichtbar. Kopfzeile (Icon oben links) und Fußzeile (Titel links, „Refresh" rechts) gehören dem Host und sind nicht änderbar. Bitte als Rahmen mitzeichnen, aber nicht umgestalten.
- **Layout:** Die Umsetzung erfolgt mit Adaptive Cards, also Zeilen und Spalten. Karten gibt es in genau den zwei Flächen, die im Wetter-Screenshot zu sehen sind: Grundfläche und leicht abgesetzte Kachel.
- **Text:** nur in den Windows-Stufen klein / normal / mittel / groß / sehr groß, normal oder fett, Standardfarbe oder gedämpft, dazu Akzent-, Warn- und Fehlerfarbe des Systems.
- **Grafik:** Alles darüber hinaus (Fortschrittsbalken, Ringe, Markenfarbe, Symbole) wird als Bild eingesetzt. Solche Grafiken dürfen frei gestaltet sein, enthalten aber keinen Text. Text kommt immer vom System, damit Schrift und Kontrast stimmen.
- **Nicht möglich:** Animation, Hover, Schatten, eigene Eckenradien an Karten.
- **Themes:** muss in Dunkel und Hell funktionieren. Bevorzugt sind Grafikfarben, die in beiden Themes ohne Umschalten tragen.

## Varianten-Ideen

Als Anregung, nicht als Vorgabe:

- **A, Kacheln nebeneinander** wie beim Wetter: je Limit eine Kachel mit großer Prozentzahl, Balken, Reset-Zeit
- **B, Zeilen untereinander** wie beim Speicher: links Bezeichnung und Reset, Mitte durchgehender Balken, rechts große Zahl
- **C, Ringe:** je Limit ein Ring mit der Zahl daneben
- **D, ein Hauptwert groß** (das knappste Limit), die übrigen kompakt daneben

## Zusätzlich: Dock-Icons

Kleiner Umfang. Icon-Satz für die Dock-Leiste (16–20 px, einfarbig) für Session, Woche und Modell-Limit, je eine Fassung für Dunkel und Hell plus eine Warnfassung in Markenfarbe. Der Bestand liegt in `ClaudeUsage/Assets/icons/`.

## Gewünschtes Handoff

Ordner `docs/design/handoff/` mit:

- der gewählten Variante als Bild, Dunkel und Hell, alle Zustände
- Maßen: Abstände, Balkenhöhe und -radius, Ringdicke, Spaltenbreiten
- Farben als Hex je Theme (Balkenfüllung, Balkenspur, Warnfarbe)
- der Zuordnung, welcher Text in welcher Windows-Stufe steht
- Grafiken und Icons als SVG
- den exakten Texten (englisch, wie bisher in der App)
