# Claude Code Graphical CLI by Kotsch.Tech

Grafische Oberfläche (Windows, WPF) für Claude Code mit mehreren Konten auf einem PC.

- Mehrere Anthropic-Konten, je eigener Konfigurationsordner (`CLAUDE_CONFIG_DIR`)
- Ordner- und Projektauswahl, Modell, Berechtigungen und Sitzungsart per Klick
- Eingebettetes Terminal (ConPTY + xterm.js in WebView2), mehrere Sitzungen als Reiter
- Nutzung pro Konto und Projekt, mit geschätzten Kosten in Dollar und Euro (API-Listenpreise)
- Echte Plan-Limits (5-Stunden und Woche) über das offizielle Statusleisten-JSON von Claude Code

Inoffizielles Werkzeug, nicht von Anthropic.

## Bauen

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

Voraussetzung: .NET 8 SDK oder neuer, WebView2-Laufzeit (bei Windows 11 dabei).