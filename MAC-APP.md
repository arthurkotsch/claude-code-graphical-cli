# Übergabe für die Mac-App (SwiftUI)

Ziel: dieselbe App wie unter Windows, nativ für macOS. Dieses Dokument ist die Anleitung für den Agenten, der sie auf dem Mac baut. Die Windows-Version in diesem Repo ist die Referenz (WPF, .NET 8). Ein Swift-Projekt existiert noch nicht.

## Was die App tut

Claude Code mit mehreren Konten auf einem Rechner starten. Jedes Konto ist ein eigener Konfigurationsordner (`CLAUDE_CONFIG_DIR`). Die App zeigt je Konto die echten Plan-Limits, schlägt vor, welches Konto jetzt sinnvoll ist, und startet `claude` in einem eingebetteten Terminal mit Reitern.

## Entscheidungen (mit dem Projektinhaber geklärt)

- Oberfläche: SwiftUI, nativ. Kein Electron, kein Tauri.
- Terminal: Bibliothek SwiftTerm (`LocalProcessTerminalView`), kein WebView.
- Aufbau: Swift Package mit Bibliothek `CCGCore` (Logik, ohne UI) und ausführbarem Ziel für die Oberfläche. So lässt sich die Logik mit Tests prüfen.
- Design: Claude-Code-Look beibehalten. Anthrazit, Kupfer `#D97757`, Monospace-Schrift, Pixel-Maskottchen. Dunkel, Hell und "wie System". Das Terminal bleibt immer dunkel.
- Sprache der Oberfläche: Deutsch. Englisch ist später möglich.
- Marke: "Claude Code Graphical CLI by Kotsch.Tech". Nie "Claude Code 2".

## Was aus dem Windows-Code zu übernehmen ist

Alle Pfade relativ zur Repo-Wurzel.

| Windows-Datei | Inhalt | Mac-Umsetzung |
|---|---|---|
| `Models.cs` | Konto, Konfiguration, Speicher, Start-Umgebung | `Codable`-Strukturen, JSON in `~/Library/Application Support/ClaudeCodeGraphicalCLI/config.json` |
| `Limits.cs` | Limit-Datei lesen, Statusleisten-Skript, Hintergrund-Abruf | siehe Abschnitt Limits |
| `UsageService.cs` | Sitzungsprotokolle (`*.jsonl`) auswerten, Kosten schätzen | 1:1 portieren, Preise und Formeln unverändert |
| `Advisor.cs` | Empfehlung (welches Konto, wann viel arbeiten, bremsen) | 1:1 portieren, reine Rechnung, gut testbar |
| `MainWindow.*` | Startseite, Konten, Projekte, Reiter | SwiftUI-Ansichten |
| `SettingsWindow.*` | Einstellungen | SwiftUI-Formular |
| `TerminalView.cs` | Terminal, eigene Nachrichten farbig hinterlegt | in SwiftTerm nachbauen (Zeilen mit `❯` am Anfang hervorheben) |
| `Theme.cs`, `Mascot.cs` | Farben, Maskottchen | `Color`-Paletten, Maskottchen als `Canvas` (13x7 Raster, siehe `Mascot.cs`) |

## Limits (der wichtigste Teil)

Die echten Prozente (5-Stunden-Fenster und Woche) liefert nur Claude Code selbst: an ein Statusleisten-Skript, als JSON mit `rate_limits.five_hour.used_percentage`, `rate_limits.five_hour.resets_at` und dasselbe für `seven_day`. Das Skript schreibt pro Konto `limits-<kontoid>.json`:

```json
{"at":1797342390,"five_hour":{"pct":100,"resets":1797357600},"seven_day":{"pct":17,"resets":1797685200}}
```

`resets` ist Unix-Sekunden. Ein Fenster mit `resets` in der Vergangenheit gilt als zurückgesetzt (0 % genutzt).

Unter Windows ist das Skript PowerShell. Auf dem Mac gibt es kein `jq` und nicht sicher Python. Vorschlag: Die App selbst bekommt einen Modus `--statusline`, liest das JSON von stdin, schreibt die Datei und gibt eine kurze Zeile aus. Die Einstellungsdatei für Claude Code:

```json
{"statusLine":{"type":"command","command":"'/Pfad/zur/App' --statusline","refreshInterval":5}}
```

Sie wird mit `claude --settings <datei>` übergeben. Die Umgebungsvariable `CCGUI_ACCOUNT` (Konto-ID) setzt die App beim Start jeder Sitzung. `refreshInterval` (Sekunden, ab Claude Code 2.1.97) lässt Claude Code die Statusleiste regelmäßig neu ausführen, sonst bleiben die Werte während langer Arbeit alt. Die App prüft die Limit-Datei alle 2 Sekunden auf Änderung.

Hintergrund-Abruf (optional, zweite Ausbaustufe): Windows startet unsichtbar eine Haiku-Minisitzung (`--model haiku`), bestätigt den Ordner-Vertrauensdialog, sendet "ok" und wartet, bis die Limit-Datei neu geschrieben ist. Ablauf steht in `LimitProbe.Run` in `Limits.cs`. Auf dem Mac mit SwiftTerms `LocalProcess` ohne Oberfläche möglich.

## Konten, Anmeldung, Plan

- Konto = Ordner. Leerer Ordner bedeutet Standard `~/.claude`. Die Anmeldedaten und `.claude.json` liegen darin (Standardkonto: `~/.claude.json`).
- Angemeldet erkennt man an `.claude.json` mit `oauthAccount.emailAddress`.
- Unter Windows liegt das Token in `.credentials.json` (daraus kommt der Plan: Max 5x, Pro, Team). **Auf dem Mac liegt es nach bisherigem Kenntnisstand im Schlüsselbund, nicht in einer Datei. Das ist nicht geprüft.** Vorschlag: Plan-Anzeige nur aus der Datei, wenn sie existiert, sonst weglassen. Den Schlüsselbund nicht lesen, das löst eine Passwortabfrage aus und berührt das Token.
- Anmelden: Sitzung mit `claude auth login` im gewählten Konto.
- Start-Umgebung: Variablen `CLAUDE_CODE_*` (außer `CLAUDE_CODE_GIT_BASH_PATH`), `CLAUDE_AGENT_*`, `CLAUDECODE` entfernen, sonst übernimmt die CLI ein fremdes Konto. `CLAUDE_CONFIG_DIR` setzen, `TERM=xterm-256color`, `COLORTERM=truecolor`.
- `claude` finden: `~/.local/bin/claude`, `/opt/homebrew/bin/claude`, `/usr/local/bin/claude`, sonst über eine Login-Shell (`/bin/zsh -lc`).
- Sitzungsart: Neu, Fortsetzen (`--continue`), Auswählen (`--resume`). Modell: Standard, Opus, Sonnet, Haiku (`--model`). Berechtigungen: Nachfragen, Bearbeiten erlauben, Planmodus, alles erlauben.

## Empfehlungslogik (aus `Advisor.cs`)

- Nutzbar ab 15 % frei. Bestes Konto ist das mit dem größten Wert aus dem kleineren der beiden Frei-Anteile (5 Stunden, Woche).
- "Viel arbeiten": Wochen-Reset in höchstens 2 Tagen und mindestens 25 % frei.
- "Luft nach oben": Reset in höchstens 4 Tagen und das bisherige Wochentempo, auf sieben Tage hochgerechnet, liegt unter 60 %.
- "Bremsen": Beim bisherigen Tempo ist die Woche vor dem Reset voll, es sind weniger als 50 % frei, und es gibt noch ein nutzbares Konto.
- Ein 5-Stunden-Fenster ab 75 % bekommt eine Warnzeile. Die letzte Zeile zeigt alle Reset-Zeiten. Höchstens 4 Zeilen.

Die Schwellen sind in `Advisor.cs` fest im Code. Tests sollten drei Fälle abdecken: normal, kurz vor dem Wochen-Reset mit viel frei, alle Konten fast voll.

## Nutzung und Kosten (aus `UsageService.cs`)

Quelle: `<Konto-Ordner>/projects/**/*.jsonl`. Pro Zeile mit `"usage":{` und `"role":"assistant"` zählen Eingabe-, Ausgabe-, Cache-Lese- und Cache-Schreib-Tokens, je Nachrichten-ID nur der letzte Eintrag. Das Ergebnis wird je Datei zwischengespeichert (Größe plus Änderungszeit). Die Kosten sind eine Schätzung zu API-Listenpreisen und müssen so beschriftet bleiben ("≈"). Euro-Kurs einstellbar, Standard 0,92.

## Auf dem Mac prüfen, bevor man es verspricht

1. Wo liegen die Anmeldedaten und der Plan wirklich (Schlüsselbund oder Datei)?
2. Schreibt die Statusleiste mit `refreshInterval` unter macOS dieselben Werte?
3. SwiftTerm: Version im Paket festlegen und die Signatur von `startProcess` prüfen.
4. Signierung und Notarisierung: ohne Apple-Entwicklerkonto startet die App nur nach Rechtsklick, Öffnen.

## Testdaten ohne echte Konten

Die Windows-App läuft mit `CCGUI_DEMO_DIR` komplett in einem Beispielordner. `Tools/make-demo-data.ps1` erzeugt drei erfundene Konten, Projekte, Nutzungsdateien und Limit-Dateien. Dieselbe Idee auf dem Mac verwenden, damit Screenshots keine echten Daten zeigen.

## Regeln für das Repo

- Git-Identität im Repo: `Kotsch.Tech <noreply@kotsch.tech>`. Keine echte E-Mail-Adresse in Commits oder Dateien.
- Keine Tokens, keine Passwörter, keine echten Konto-Daten einchecken.
- README und Texte: keine Gedankenstriche (lange und mittellange), Überschriften in Satzschreibung.
