<div align="center">

<img src="docs/img/banner.svg" alt="Claude Code Graphical CLI by Kotsch.Tech" width="100%">

<br>

![Windows 10 und 11](https://img.shields.io/badge/Windows-10%20%7C%2011-D97757?style=for-the-badge&logo=windows&logoColor=white)
![.NET 8](https://img.shields.io/badge/.NET-8%20WPF-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![WebView2 und xterm.js](https://img.shields.io/badge/Terminal-ConPTY%20%2B%20xterm.js-1F1D1B?style=for-the-badge)
![Inoffiziell](https://img.shields.io/badge/Anthropic-inoffiziell-8A7F73?style=for-the-badge)

**[Download](https://github.com/arthurkotsch/claude-code-graphical-cli/releases/latest)** ·
**[Funktionen](#funktionen)** ·
**[So funktioniert es](#so-funktioniert-es)** ·
**[Selbst bauen](#selbst-bauen)** ·
**[Fragen](#fragen-und-antworten)** ·
**[English](#english)**

</div>

---

Claude Code Graphical CLI startet [Claude Code](https://code.claude.com) per Klick, mit **mehreren Konten auf einem PC**. Jedes Konto bekommt einen eigenen Konfigurationsordner. Die App zeigt pro Konto, wie viel vom 5-Stunden-Limit und vom Wochenlimit verbraucht ist, wie viele Tokens ein Projekt gekostet hat, und hostet das Terminal gleich mit.

<p align="center">
  <img src="docs/img/start.png" alt="Startseite mit Konten, Projekten und Startoptionen" width="860">
</p>

## Funktionen

| | |
|---|---|
| **Mehrere Konten** | Jedes Konto läuft mit eigenem `CLAUDE_CONFIG_DIR`. Eigene Anmeldung, eigener Verlauf, eigenes Logo mit Zoom-Editor, Abo-Plakette (Pro, Max 5x, Max 20x). |
| **Echte Plan-Limits** | 5-Stunden- und Wochenlimit mit Reset-Zeit, direkt aus den Daten von Claude Code. Dieselben Werte wie in der Claude-Code-Desktop-App, nicht geschätzt. |
| **Empfehlung oben** | Zeigt, welches Konto du jetzt nutzen solltest, wann welches Limit zurückgesetzt wird und wann sich viel Arbeit lohnt (zum Beispiel kurz vor dem Wochen-Reset mit viel freiem Anteil). Gerechnet wird nur aus den echten Prozenten und Reset-Zeiten. |
| **Projekte als Karten** | Angeheftet, zuletzt benutzt, mit Tokens, Sitzungen und Kosten je Projekt. Suche und Stern zum Anheften. |
| **Start per Klick** | Sitzung (neu, fortsetzen, auswählen), Modell, Berechtigungen und weitere Argumente. Der fertige Befehl steht farbig darunter. |
| **Eingebettetes Terminal** | ConPTY und xterm.js in WebView2, mehrere Sitzungen als Reiter. Alternativ Windows Terminal oder PowerShell. |
| **Nutzung und Kosten** | Heute, 7 Tage, 30 Tage, gesamt. Diagramm der letzten 14 Tage, Modelle, Top-Projekte, Kosten in Dollar und Euro. |
| **Dunkel, Hell oder wie Windows** | Das Design wechselt sofort, ohne Neustart. Das eingebettete Terminal bleibt dunkel. |
| **Einstellbar** | Kompakte oder ausführliche Kontokarten, Schriftgröße im Terminal, Abstand der Limit-Abrufe (oder aus), Euro-Kurs, Start auf der Nutzungsseite. |
| **Eigene Nachrichten abgehoben** | Im eingebetteten Terminal sind deine Eingaben farbig hinterlegt, damit du sie von Claudes Antworten unterscheidest. |

<details>
<summary><b>Hell-Modus und Einstellungen ansehen</b></summary>
<br>
<p align="center">
  <img src="docs/img/light.png" alt="Startseite im Hell-Modus" width="640">
  <img src="docs/img/settings.png" alt="Einstellungen mit Design, Terminal, Limits und Kosten" width="330">
</p>

</details>

<details>
<summary><b>Nutzungsseite ansehen</b></summary>
<br>
<p align="center">
  <img src="docs/img/usage.png" alt="Nutzungsseite mit Tokens, Kosten, Tagesdiagramm, Modellen und Top-Projekten" width="860">
</p>

Die Zahlen auf den Screenshots stammen aus erfundenen Beispieldaten (siehe [Demo-Modus](#demo-modus)).

</details>

<details>
<summary><b>Was die Kosten bedeuten</b></summary>
<br>

Die Beträge sind eine **Schätzung zu den API-Listenpreisen** je Modellfamilie. Mit einem Abo (Pro oder Max) zahlst du den Festpreis des Plans, nicht diese Summe. Sie zeigt, was dieselbe Nutzung über die API kosten würde.

Tokens sind Eingabe plus Ausgabe plus Cache-Schreiben. Cache-Lesen wird bei den Tokens nicht mitgezählt, aber beim Preis (mit 0,1 Faktor). Der Euro-Betrag nutzt einen festen Kurs von 0,92 und wird nicht live abgefragt.

</details>

## So funktioniert es

```mermaid
flowchart LR
    A["Konto wählen<br/>(eigener Ordner)"] --> B["App startet claude<br/>mit CLAUDE_CONFIG_DIR"]
    B --> C["Eingebettetes Terminal<br/>(ConPTY + xterm.js)"]
    B -. "--settings: Statusleiste" .-> D["statusline.ps1<br/>schreibt limits-ID.json"]
    D --> E["Limit-Balken<br/>im Kontokasten"]
    F["Sitzungsprotokolle<br/>projects/*.jsonl"] --> G["Nutzung und Kosten"]
```

- **Konten:** Die App legt je Konto einen Ordner an (zum Beispiel `~/.claude-agentur`) und startet `claude` mit `CLAUDE_CONFIG_DIR` darauf. Das Hauptkonto nutzt den Standardordner `~/.claude`.
- **Limits:** Claude Code übergibt `rate_limits` (5 Stunden und 7 Tage, mit Reset-Zeit) an das Skript der Statusleiste. Die App startet jede Sitzung mit einer eigenen Statusleiste, die diese Werte in eine kleine Datei schreibt, und liest sie alle 20 Sekunden.
- **Empfehlung:** Aus den Prozenten und Reset-Zeiten beider Fenster leitet die App ab, welches Konto am meisten frei hat, ob die Woche vor dem Reset noch viel Luft lässt (Hinweis "viel arbeiten") und ob das bisherige Tempo bis zum Reset nicht reicht (Hinweis "bremsen"). Die Regeln stehen in `Advisor.cs`.
- **Aktuelle Werte ohne offene Sitzung:** Ist für ein Konto kein Fenster offen, startet die App alle 5 Minuten unsichtbar eine kurze Haiku-Sitzung, wartet auf die Werte und beendet sie wieder. Das kostet pro Lauf eine winzige Anfrage. Es gilt nur für angemeldete Konten im eingebetteten Modus und nicht, wenn für das Konto schon ein Fenster offen ist.
- **Nutzung:** Gelesen werden die lokalen Protokolle `projects/*.jsonl` des Kontos. Neue und geänderte Dateien werden nachgelesen, der Rest kommt aus einem Zwischenspeicher.

<details>
<summary><b>Datenschutz: Was die App liest und speichert</b></summary>
<br>

- Die App sendet selbst **nichts ins Netz**. Alles geschieht lokal, nur `claude` selbst spricht mit Anthropic.
- Gelesen werden: `.claude.json` (nur die E-Mail-Adresse für die Anzeige), `.credentials.json` (nur ob angemeldet und welcher Plan, das Token wird nicht verwendet) und die Sitzungsprotokolle (nur Zeitpunkt, Modell, Token-Zahlen und Arbeitsordner).
- Gespeichert wird unter `%APPDATA%\ClaudeCodeGraphicalCLI`: Konten, Einstellungen, Logos, Zwischenspeicher der Nutzung und die Limit-Dateien.

</details>

## Download

1. Neueste Version unter **[Releases](https://github.com/arthurkotsch/claude-code-graphical-cli/releases/latest)** laden. Es ist eine einzelne `.exe`, die nicht installiert werden muss.
2. Voraussetzung: [Claude Code](https://code.claude.com/docs/en/setup) ist installiert und Windows hat die WebView2-Laufzeit (bei Windows 11 dabei).
3. Starten, ein Konto auswählen oder mit **Neues Konto** anlegen, **Anmelden** klicken, Ordner wählen, **Claude starten**.

Die Datei ist nicht signiert. Windows SmartScreen kann deshalb beim ersten Start warnen: **Weitere Informationen** und dann **Trotzdem ausführen**.

## Selbst bauen

Voraussetzung: .NET 8 SDK oder neuer.

```powershell
git clone https://github.com/arthurkotsch/claude-code-graphical-cli.git
cd claude-code-graphical-cli
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

Das Ergebnis liegt in `dist\ClaudeCodeGraphicalCLI.exe`. Für eine schnelle Prüfung reicht `dotnet build -c Release`.

### Demo-Modus

Mit der Umgebungsvariable `CCGUI_DEMO_DIR` läuft die App komplett in einem Beispielordner und fasst weder deine echten Konten noch deine Verläufe an. Die Screenshots oben sind so entstanden.

```powershell
.\Tools\make-demo-data.ps1 -Root C:\ccgui-demo
$env:CCGUI_DEMO_DIR = 'C:\ccgui-demo'
.\dist\ClaudeCodeGraphicalCLI.exe
```

<details>
<summary><b>Aufbau des Projekts</b></summary>
<br>

| Datei | Inhalt |
|---|---|
| `MainWindow.xaml(.cs)` | Startseite, Konten, Projektkarten, Nutzungsseite |
| `MainWindow.Sessions.cs` | Eingebettete Sitzungen und Reiter |
| `PtySession.cs`, `TerminalView.cs` | ConPTY und xterm.js in WebView2 |
| `Limits.cs` | Statusleisten-Skript, Limit-Dateien, unsichtbarer Abruf |
| `UsageService.cs` | Einlesen der Protokolle, Preise, Zusammenfassung |
| `Models.cs` | Konten, Einstellungen, Start-Befehl, Logos |
| `AccountDialog.xaml(.cs)` | Konto bearbeiten, Logo-Editor mit Zoom |
| `Theme.cs`, `App.xaml` | Farben und Stile |
| `Web/` | xterm.js (MIT-Lizenz, siehe `xterm-LICENSE.txt`) |

</details>

## Fragen und Antworten

<details>
<summary><b>Ist das ein offizielles Anthropic-Produkt?</b></summary>
<br>
Nein. Es ist ein unabhängiges Werkzeug von Kotsch.Tech. Claude und Claude Code gehören Anthropic.
</details>

<details>
<summary><b>Warum zeigt ein Konto "nicht angemeldet"?</b></summary>
<br>
Die App wertet aus, ob im Kontoordner wirklich eine Anmeldung gespeichert ist. Klicke <b>Anmelden</b>, dann öffnet sich der Login von Claude Code für genau dieses Konto.
</details>

<details>
<summary><b>Die Limit-Balken sind leer</b></summary>
<br>
Claude Code liefert die Limits erst nach der ersten Antwort in einer Sitzung, und nur für Pro- und Max-Konten. Mit API-Schlüssel gibt es keine Plan-Limits. Beim nächsten Abruf (spätestens nach 5 Minuten) füllen sich die Balken.
</details>

<details>
<summary><b>Wo liegen meine Daten?</b></summary>
<br>
Einstellungen und Konten unter <code>%APPDATA%\ClaudeCodeGraphicalCLI</code>, die Claude-Daten wie bisher in den Kontoordnern (<code>~/.claude</code> und die von der App angelegten).
</details>

---

## English

**Claude Code Graphical CLI** is a Windows desktop app (.NET 8, WPF) that launches [Claude Code](https://code.claude.com) with **several accounts on one PC**. Each account gets its own config folder (`CLAUDE_CONFIG_DIR`). The app shows the real 5-hour and weekly plan limits per account, usage and estimated API-price costs per project, and hosts the terminal itself (ConPTY and xterm.js in WebView2) with tabs. The interface is in German.

Download the single-file `.exe` from [Releases](https://github.com/arthurkotsch/claude-code-graphical-cli/releases/latest), or build it with the command in [Selbst bauen](#selbst-bauen). This is an unofficial tool and not affiliated with Anthropic.

---

<div align="center">

Lizenz: [MIT](LICENSE) · Gebaut von **[Kotsch.Tech](https://kotsch.tech)** · [Instagram](https://www.instagram.com/kotsch.tech/) · [LinkedIn](https://www.linkedin.com/company/146884207/) · [App Store](https://apps.apple.com/de/developer/arthur-hardy-kotsch/id1883672516)

</div>
