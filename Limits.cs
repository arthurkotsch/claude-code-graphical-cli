using System.IO;
using System.Text;
using System.Text.Json;

namespace ClaudeCodeGraphicalCLI;

public class LimitWindow
{
    public double Pct;
    public DateTime Resets;
    public bool Valid => Resets > DateTime.Now;
}

public class LimitInfo
{
    public LimitWindow Five, Seven;
    public DateTime At;
}

/// <summary>
/// Echte Plan-Limits (5-Stunden / Woche in Prozent) wie in /usage.
/// Claude Code übergibt sie offiziell an ein Statusleisten-Skript (rate_limits im statusLine-JSON).
/// Unser Skript speichert sie pro Konto in eine Datei; die App liest nur diese Datei.
/// </summary>
public static class LimitsService
{
    static string Dir => Store.AppDir;
    public static string ScriptPath => Path.Combine(Dir, "statusline.ps1");
    public static string SettingsPath => Path.Combine(Dir, "statusline.settings.json");
    public static string FilePath(string id) => File_(id);
    static string File_(string id) => Path.Combine(Dir, $"limits-{id}.json");

    const string Script = @"$ErrorActionPreference = 'SilentlyContinue'
$raw = [Console]::In.ReadToEnd()
try { $j = $raw | ConvertFrom-Json } catch { $j = $null }
$id = $env:CCGUI_ACCOUNT
$parts = @()
if ($j -and $j.rate_limits) {
    $o = [ordered]@{ at = [long][DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }
    foreach ($k in 'five_hour', 'seven_day') {
        $w = $j.rate_limits.$k
        if ($w -and $null -ne $w.used_percentage) {
            $o[$k] = [ordered]@{ pct = [double]$w.used_percentage; resets = [long]$w.resets_at }
        }
    }
    if ($id) {
        $dir = Join-Path $env:APPDATA 'ClaudeCodeGraphicalCLI'
        ($o | ConvertTo-Json -Depth 4 -Compress) | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $dir ('limits-' + $id + '.json'))
    }
    if ($j.rate_limits.five_hour) { $parts += ('5 Std. {0:0} %' -f $j.rate_limits.five_hour.used_percentage) }
    if ($j.rate_limits.seven_day) { $parts += ('Woche {0:0} %' -f $j.rate_limits.seven_day.used_percentage) }
}
$name = ''
if ($j -and $j.model -and $j.model.display_name) { $name = [string]$j.model.display_name }
$line = (@($name) + $parts | Where-Object { $_ }) -join '  ·  '
[Console]::Out.Write($line)
";

    /// <summary>Legt Skript und Einstellungsdatei an (nur beim Start nötig).</summary>
    public static void Ensure()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(ScriptPath, Script, new UTF8Encoding(true));
            var ps = ScriptPath.Replace('\\', '/');
            var cmd = $"powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{ps}\"";
            var json = JsonSerializer.Serialize(new { statusLine = new { type = "command", command = cmd, refreshInterval = 5 } });
            File.WriteAllText(SettingsPath, json);
        }
        catch { }
    }

    public static LimitInfo Read(string accountId)
    {
        try
        {
            var p = File_(accountId);
            if (!File.Exists(p)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(p).TrimStart('﻿'));
            var r = doc.RootElement;
            var li = new LimitInfo { At = FromEpoch(r.TryGetProperty("at", out var a) ? a.GetInt64() : 0) };
            li.Five = Win(r, "five_hour"); li.Seven = Win(r, "seven_day");
            return li.Five == null && li.Seven == null ? null : li;
        }
        catch { return null; }
    }

    static LimitWindow Win(JsonElement r, string name)
    {
        if (!r.TryGetProperty(name, out var w)) return null;
        return new LimitWindow { Pct = w.GetProperty("pct").GetDouble(), Resets = FromEpoch(w.GetProperty("resets").GetInt64()) };
    }

    static DateTime FromEpoch(long s) => DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime;
}

/// <summary>
/// Holt die aktuellen Limit-Prozente selbst: startet unsichtbar eine Mini-Sitzung (Haiku, eine Kurznachricht),
/// wartet bis das Statusleisten-Skript die Werte geschrieben hat und beendet sie wieder.
/// </summary>
public static class LimitProbe
{
    public static async Task<bool> Run(Account a, string exe)
    {
        var file = LimitsService.FilePath(a.Id);
        var before = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
        var work = Path.Combine(Store.AppDir, "probe"); Directory.CreateDirectory(work);
        var pty = new PtySession();
        var seen = new StringBuilder();
        bool trusted = false, sent = false; var lastTrust = DateTime.MinValue;
        pty.Output += b =>
        {
            lock (seen) { seen.Append(Encoding.UTF8.GetString(b)); if (seen.Length > 20000) seen.Remove(0, 10000); }
        };
        try
        {
            var args = $"--model haiku --settings \"{LimitsService.SettingsPath}\"";
            pty.Start(Launcher.BuildCommandLine(exe, args), work, Launcher.BuildEnv(a, false), 110, 30);
            var t0 = DateTime.UtcNow;
            while ((DateTime.UtcNow - t0).TotalSeconds < 75 && pty.Running)
            {
                await Task.Delay(700);
                string s; lock (seen) s = seen.ToString();
                var flat = System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(s, "\u001b\\[[0-9;?<>=]*[ -/]*[@-~]", ""), "\\s+", "");
                if (!sent && flat.Contains("Yes,Itrust", StringComparison.OrdinalIgnoreCase) && (DateTime.UtcNow - lastTrust).TotalSeconds > 3)
                {   // Vorauswahl ist "Nein, beenden": erst nach unten, dann Enter
                    trusted = true; await Task.Delay(1200);
                    pty.Write("\u001b[B"); await Task.Delay(500); pty.Write("\r");
                    lastTrust = DateTime.UtcNow; lock (seen) seen.Clear(); continue;
                }
                if (!sent && (DateTime.UtcNow - t0).TotalSeconds > (trusted ? 4 : 6) && s.Contains("?"))
                { sent = true; pty.Write("ok"); await Task.Delay(400); pty.Write("\r"); }
                else if (!sent && (DateTime.UtcNow - t0).TotalSeconds > 12) { sent = true; pty.Write("ok"); await Task.Delay(400); pty.Write("\r"); }
                if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > before) { await Task.Delay(500); return true; }
            }
            return false;
        }
        catch { return false; }
        finally
        {
            try { string s; lock (seen) s = seen.ToString(); File.WriteAllText(Path.Combine(Store.AppDir, "probe-log.txt"), s); } catch { }
            try { pty.Kill(); } catch { } try { pty.Dispose(); } catch { }
        }
    }
}