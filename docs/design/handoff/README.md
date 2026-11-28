# Handoff: Claude-Usage-Widget, Flyout und Dock-Icons

Stand: 12.11.2026. Grundlage ist `docs/design/briefing.md`.

## 1. Entscheidung

- **Standard-Layout ist Variante B (Zeilen).**
- **Alle vier Varianten bleiben erhalten** und sind in den Einstellungen des Widgets umschaltbar.
- **Die neuen Dock-Icons sind Standard**, die bisherigen Icons bleiben als Alternative wählbar.
- Farblogik (Annahme, nicht ausdrücklich bestätigt): Balken und Ringe sind neutral grau, die Markenfarbe erscheint nur bei einem Limit unter 20 %.

### Einstellungen

Zwei neue Einträge in den Einstellungen der Erweiterung, jeweils als Auswahlliste (im Toolkit z. B. `ChoiceSetSetting`):

| Schlüssel | Beschriftung | Werte (Anzeige) | Standard |
|---|---|---|---|
| `flyoutLayout` | Flyout layout | `rows` (Rows), `tiles` (Tiles), `rings` (Rings), `focus` (Focus) | `rows` |
| `dockIcons` | Dock icons | `new` (New), `classic` (Classic) | `new` |

Zuordnung der Layouts: `tiles` = A, `rows` = B, `rings` = C, `focus` = D.

Eine Änderung soll ohne Neustart wirken: Flyout beim nächsten Öffnen, Dock-Icons sofort.

## 2. Inhalt dieses Ordners

| Pfad | Inhalt |
|---|---|
| `bilder/A-kacheln/`, `B-zeilen/`, `C-ringe/`, `D-hauptwert/` | Je Variante 14 PNG (2×): sieben Zustände in `-dark` und `-light` |
| `bilder/dock-icons.png` | Neue Dock-Icons in allen Fassungen |
| `grafiken/` | Balken, Ringe, Warndreieck und Fehlersymbol als SVG (Beispielwerte) |
| `icons/` | Neue Dock-Icons als SVG, 20 px |

Zustände in den Dateinamen: `normal`, `low` (knapp), `stale` (veraltet), `error` (Fehler ohne Daten), `reset-unknown`, `limits-2` (ohne Tarif), `limits-4`.

Die Bilder sind mit Inter als Ersatzschrift gerendert. Im Widget kommt der Text vom System (Segoe UI Variable); Laufweiten weichen daher leicht ab.

## 3. Gemeinsames Gerüst (alle Varianten)

- Inhaltsfläche 770 × 330 px, Innenabstand links/rechts 20 px, oben 6 px.
- Erste Zeile: zwei Spalten. Links der Tarif, rechts „Last updated …“. Fehlt der Tarif, bleibt die linke Spalte leer.
- Abstand zwischen erster Zeile und den Limits: 12 px (Variante B: 10 px).
- Kacheln nutzen die abgesetzte Fläche des Hosts, Abstand zwischen Kacheln 8 px.
- Ein Limit gilt als knapp bei unter 20 % übrig.
- Bei 100 % ist der Balken oder Ring voll, bei 0 % bleibt nur die Spur (Mindestbreite der Füllung = Balkenhöhe, sobald der Wert über 0 liegt).

### Zustände

| Zustand | Darstellung |
|---|---|
| Normal | Füllung neutral |
| Knapp | Füllung des betroffenen Limits in Markenfarbe, Warndreieck (14 px) hinter der Bezeichnung. Textfarbe bleibt Standard. |
| Veraltet | Der Grund ersetzt „Last updated …“ in der ersten Zeile, Textfarbe Warnung. Werte bleiben sichtbar. |
| Fehler ohne Daten | Nur Symbol (32 px), Titel und Hinweis. A, C, D: in einer Kachel mit 20 px Innenabstand. B: auf der Grundfläche unter einer Trennlinie, 16 px Abstand oben. Abstand Symbol zu Text 16 px. |
| Reset-Zeit unbekannt | „Resets —“ |

## 4. Maße je Variante

### B · Zeilen (`rows`, Standard)

- Je Limit eine Zeile auf der Grundfläche, darüber eine Trennlinie (Separator des Hosts).
- Zeile: 12 px Abstand oben und unten, Höhe 62 px.
- Drei Spalten, Abstand 20 px: Bezeichnung **190 px** fest · Balken dehnt sich (384 px) · Wert **96 px** fest, rechtsbündig.
- Balken: Höhe **8 px**, Radius **4 px**.
- Linke Spalte: Bezeichnung, 2 px darunter die Reset-Zeit.
- 4 Limits belegen 248 px plus erste Zeile, passt ohne Scrollen.

### A · Kacheln (`tiles`)

- Eine Zeile mit gleich breiten Kacheln, eine je Limit.
- Kachel: Innenabstand 16 px (unten 18 px), Abstand zwischen den Elementen 12 px.
- Reihenfolge: Bezeichnung, Wert, Balken, Reset-Zeit.
- Balken: Höhe **6 px**, Radius **3 px**, Breite = Kachelbreite − 32 px (329 px bei 2, 206 px bei 3, 144 px bei 4 Limits).

### C · Ringe (`rings`)

- Kacheln im Raster: 2 Limits = 2 Spalten, 3 = 3 Spalten, 4 = 2 × 2.
- Kachel: Innenabstand 16 px, Ring links, Text rechts, Abstand 14 px.
- Ring: Durchmesser **72 px**, Strichstärke **8 px**, runde Enden, Start bei 12 Uhr im Uhrzeigersinn.
- Text: Wert, Bezeichnung, Reset-Zeit, je 2 px Abstand.

### D · Hauptwert (`focus`)

- Zwei Spalten, Abstand 8 px: Hauptkachel **300 px** fest · Rest dehnt sich.
- Hauptkachel zeigt das Limit mit dem kleinsten Rest: Innenabstand 20 px, Ring **112 px**, Strichstärke **12 px**, Abstand zum Text 18 px.
- Rechts je übrigem Limit eine Kachel (Innenabstand 12 px / 16 px, Abstand 8 px) in ursprünglicher Reihenfolge.
- Spalten in diesen Kacheln, Abstand 16 px: Bezeichnung **150 px** · Balken dehnt sich (132 px) · Wert **76 px**, rechtsbündig.
- Balken: Höhe **6 px**, Radius **3 px**.

## 5. Farben der Grafiken

Gleiche Werte in Dunkel und Hell, kein Umschalten nötig.

| Zweck | Wert | Ergebnis auf Dunkel | Ergebnis auf Hell |
|---|---|---|---|
| Füllung (normal) | `#8A8A8A` | unverändert | unverändert |
| Spur | `#808080` mit 28 % Deckkraft | ca. `#444444` auf Kachel, `#3B3B3B` auf Grundfläche | ca. `#DBDBDB` auf Kachel, `#D3D3D3` auf Grundfläche |
| Warnfarbe (knapp) | `#D97757` | unverändert | unverändert |
| Ausrufezeichen im Warndreieck | `#FFFFFF` | | |
| Fehlersymbol | `#8A8A8A` | | |
| Dock-Icon | `#FFFFFF` (Dunkel) | | `#1F1F1F` (Hell) |
| Dock-Icon, knapp | `#D97757` | | |

Verworfene Alternative: Füllung immer `#D97757`, knapp in `#E5484D`. Im Canvas über den Tweak `fill` → `brand` zu sehen.

## 6. Textstufen

Stufen nach Adaptive Cards: Small, Default, Medium, Large, ExtraLarge.

| Text | Größe | Gewicht | Farbe |
|---|---|---|---|
| Tarif | Small | normal | gedämpft |
| „Last updated …“ | Small | normal | gedämpft |
| Veraltet-Hinweis | Small | normal | Warnung |
| Prozentwert | ExtraLarge | fett | Standard |
| Prozentwert in den kompakten Zeilen von D | Medium | fett | Standard |
| „left“ | Small | normal | gedämpft |
| Bezeichnung in A | Default | normal | gedämpft |
| Bezeichnung in B und in der Hauptkachel von D | Default | fett | Standard |
| Bezeichnung in C und in den kompakten Zeilen von D | Default | normal | Standard |
| „Resets …“ | Small | normal | gedämpft |
| Fehlertitel | Medium | fett | Standard |
| Fehlerhinweis | Default | normal | gedämpft |

Wert und „left“ stehen als zwei Textläufe auf einer Grundlinie (RichTextBlock mit zwei TextRuns).

## 7. Exakte Texte

| Stelle | Text |
|---|---|
| Limits | `Session (5h)` · `Week (all models)` · `Week — {Model}` |
| Wert | `{n}%` und `left` |
| Reset Session | `Resets {HH:mm}` |
| Reset Woche | `Resets {ddd HH:mm}`, z. B. `Resets Thu 09:00` |
| Reset unbekannt | `Resets —` |
| Tarif | wie bisher, z. B. `Team · Premium seat`, `Max 5×` |
| Aktualisiert | `Last updated {HH:mm}` |
| Veraltet | `Showing data from {HH:mm} — {Grund}` |
| Host-Fußzeile | `Claude usage stats` · `Refresh` (unverändert) |

Gründe und Fehlermeldungen bleiben die Texte aus `DescribeFailure` in `UsagePage.cs`. Neu ist nur, dass der Zustand „Fehler ohne Daten“ einen Titel bekommt:

| Ursache | Titel | Hinweis |
|---|---|---|
| NoCredentials | `No credentials found` | `Sign in to Claude Code to start tracking usage.` |
| TokenExpired | `Login token expired` | `Open Claude Code (CLI or VS Code extension) once to refresh it — the value will update automatically.` |
| HttpError 429 | `Rate limited by the API` | `Next attempt at {HH:mm}.` |
| HttpError sonst | `API error {code}` | `Next attempt at {HH:mm}.` |
| NetworkError | `Network error` | `Please check your connection. Next attempt at {HH:mm}.` |
| ParseError | `Failed to parse usage data` | `Next attempt at {HH:mm}.` |

Die Titel außer „Login token expired“ sind aus den bisherigen Meldungen abgeleitet und im Entwurf nicht gezeichnet.

## 8. Grafiken

Alle Grafiken enthalten keinen Text. Balken und Ringe hängen vom Wert ab und werden zur Laufzeit erzeugt; die Dateien in `grafiken/` sind Beispiele mit festem Wert.

**Balken** (Breite `w`, Höhe `h`, Rest in Prozent `p`):

```svg
<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">
  <rect width="{w}" height="{h}" rx="{h/2}" fill="#808080" fill-opacity="0.28"/>
  <rect width="{max(h, w*p/100)}" height="{h}" rx="{h/2}" fill="{#8A8A8A | #D97757}"/>
</svg>
```

Bei `p = 0` entfällt das zweite Rechteck.

**Ring** (Durchmesser `d`, Strichstärke `s`, `r = (d − s) / 2`, `c = 2πr`):

```svg
<svg xmlns="http://www.w3.org/2000/svg" width="{d}" height="{d}" viewBox="0 0 {d} {d}" fill="none" stroke-width="{s}">
  <circle cx="{d/2}" cy="{d/2}" r="{r}" stroke="#808080" stroke-opacity="0.28"/>
  <circle cx="{d/2}" cy="{d/2}" r="{r}" stroke="{#8A8A8A | #D97757}" stroke-linecap="round"
          stroke-dasharray="{c*p/100} {c}" transform="rotate(-90 {d/2} {d/2})"/>
</svg>
```

| Datei | Verwendung |
|---|---|
| `bar-zeile-54.svg`, `bar-zeile-12-knapp.svg` | B, 384 × 8 |
| `bar-kachel-54.svg` | A bei 3 Limits, 206 × 6 |
| `bar-kompakt-54.svg` | D rechts, 132 × 6 |
| `ring-72-54.svg`, `ring-72-12-knapp.svg` | C |
| `ring-112-27.svg`, `ring-112-12-knapp.svg` | D Hauptkachel |
| `warnung.svg` | Warndreieck, 14 px |
| `fehler.svg` | Fehlersymbol, 32 px |

Noch zu prüfen: ob die Command Palette SVG als Data-URI in Adaptive-Card-Bildern annimmt. Falls nicht, die erzeugten SVG in einen Cache-Ordner schreiben und per Dateipfad einbinden.

## 9. Dock-Icons

Linien-Icons im 20-px-Raster, Strichstärke 1,5 px, runde Enden und Ecken.

| Limit | `new` | `classic` (Bestand in `ClaudeUsage/Assets/icons/`) |
|---|---|---|
| Session | `session-light.svg` / `session-dark.svg`, knapp `session-low.svg` | `claude-outline-light.svg` / `claude-outline-dark.svg`, knapp `claude-filled.svg` |
| Woche | `week-light.svg` / `week-dark.svg`, knapp `week-low.svg` | Segoe-Glyphe `` |
| Modell | `model-light.svg` / `model-dark.svg`, knapp `model-low.svg` | `fable-feather-light.svg` / `fable-feather-dark.svg`, knapp `fable-feather-low.svg` |

Benennung wie im Bestand: `-dark` ist die weiße Fassung für das dunkle Theme, `-light` die dunkle Fassung für das helle Theme. Die neuen Dateien nach `ClaudeUsage/Assets/icons/` kopieren und in `BandIcons.cs` je nach `dockIcons` auswählen.

Das Claude-Symbol im Kopf des Flyouts (`claude-filled.svg`) bleibt in beiden Einstellungen unverändert.
