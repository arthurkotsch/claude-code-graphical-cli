using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClaudeCodeGraphicalCLI;

public class Account
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    /// <summary>Leer = Standardordner (~/.claude). Sonst CLAUDE_CONFIG_DIR.</summary>
    public string Dir { get; set; } = "";
    public string Color { get; set; } = "#D97757";
    /// <summary>Pfad zum eigenen Bild (Logo) des Kontos, leer = Buchstabe.</summary>
    public string Image { get; set; } = "";
    public List<string> Projects { get; set; } = new();
    public List<string> Pinned { get; set; } = new();
    public List<string> Hidden { get; set; } = new();
}

public class AppConfig
{
    public List<Account> Accounts { get; set; } = new();
    public string Last { get; set; } = "";
    public string Session { get; set; } = "new";   // new | cont | res
    public string Model { get; set; } = "def";     // def | opus | sonnet | haiku
    public string Perm { get; set; } = "def";      // def | edit | plan | bypass
    public string Terminal { get; set; } = "wt";   // wt | ps
    public string ClaudePath { get; set; } = "";
    public bool PrivateLogin { get; set; } = true;
    /// <summary>embed = Terminal im App-Fenster, ext = externes Terminalfenster (siehe Terminal).</summary>
    public string Mode { get; set; } = "embed";
    /// <summary>dark | light | system</summary>
    public string Theme { get; set; } = "dark";
    /// <summary>Limits automatisch im Hintergrund abrufen.</summary>
    public bool ProbeOn { get; set; } = true;
    public int ProbeMinutes { get; set; } = 5;
    public double EurRate { get; set; } = 0.92;
    /// <summary>Start-Schriftgröße im Terminal.</summary>
    public int TermFont { get; set; } = 14;
    /// <summary>Beim Start zuerst die Nutzungsseite zeigen.</summary>
    public bool StartOnUsage { get; set; } = false;
    /// <summary>Kompakte Kontokarten (ohne Verbrauchszeilen).</summary>
    public bool Compact { get; set; } = false;
}

public static class Palette
{
    public static readonly string[] Colors =
        { "#D97757", "#5B8DEF", "#43B581", "#B069E3", "#E5B84B", "#E5637E", "#3FC1C9", "#8C8A82" };
    /// <summary>Oberflächenfarbe: im hellen Design automatisch auf den hellen Gegenpart abgebildet.</summary>
    public static Brush Ui(string hex) => Brush(Theme.Map(hex));
    public static Brush Brush(string hex)
    {
        try { return (Brush)new BrushConverter().ConvertFromString(hex)!; }
        catch { return Brushes.Gray; }
    }
}

public static class Store
{
    /// <summary>Mit der Umgebungsvariable CCGUI_DEMO_DIR läuft die App komplett in einem Beispielordner (Screenshots, Tests).</summary>
    public static readonly string DemoDir = Environment.GetEnvironmentVariable("CCGUI_DEMO_DIR") ?? "";
    public static readonly string AppDir = DemoDir.Length > 0
        ? Path.Combine(DemoDir, "appdata")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeCodeGraphicalCLI");
    static string CfgPath => Path.Combine(AppDir, "config.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(CfgPath))
            {
                var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(CfgPath));
                if (c != null && c.Accounts.Count > 0) return c;
            }
        }
        catch { }
        var cfg = ImportOld() ?? Fresh();
        Save(cfg);
        return cfg;
    }

    public static void Save(AppConfig c)
    {
        try
        {
            Directory.CreateDirectory(AppDir);
            File.WriteAllText(CfgPath, JsonSerializer.Serialize(c, Opt));
        }
        catch { }
    }

    static AppConfig Fresh()
    {
        var main = new Account { Name = "Hauptkonto", Dir = "", Color = Palette.Colors[1] };
        return new AppConfig { Accounts = { main }, Last = main.Id };
    }

    /// <summary>Übernimmt die Konten des früheren PowerShell-Starters (gleiche Ordner, gleiche Anmeldung).</summary>
    static AppConfig ImportOld()
    {
        try
        {
            var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeLauncher", "config.json");
            if (!File.Exists(old)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(old, Encoding.UTF8).TrimStart('﻿'));
            var cfg = new AppConfig();
            int i = 0;
            foreach (var p in doc.RootElement.GetProperty("profiles").EnumerateArray())
            {
                var dir = p.GetProperty("dir").GetString() ?? "";
                var a = new Account
                {
                    Name = p.GetProperty("name").GetString() ?? "Konto",
                    Dir = dir,
                    Color = dir == "" ? Palette.Colors[1] : Palette.Colors[i++ == 0 ? 0 : 2]
                };
                foreach (var pr in p.GetProperty("projects").EnumerateArray())
                    if (pr.GetString() is { Length: > 0 } s) a.Projects.Add(s);
                cfg.Accounts.Add(a);
            }
            if (cfg.Accounts.Count == 0) return null;
            cfg.Last = cfg.Accounts.Last().Id;
            return cfg;
        }
        catch (Exception ex)
        {
            try { Directory.CreateDirectory(AppDir); File.WriteAllText(Path.Combine(AppDir, "import-error.txt"), ex.ToString()); } catch { }
            return null;
        }
    }
}

public static class AccountService
{
    public static string UserHome => Store.DemoDir.Length > 0
        ? Path.Combine(Store.DemoDir, "home")
        : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Abo-Art aus der lokalen Anmeldung, z. B. "Max 5x · 100 $". Leer, wenn unbekannt.</summary>
    public static string ReadPlan(Account a)
    {
        try
        {
            var f = Path.Combine(ConfigDir(a), ".credentials.json");
            if (!File.Exists(f)) return "";
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f).TrimStart((char)0xFEFF));
            if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var o)) return "";
            string type = o.TryGetProperty("subscriptionType", out var st) ? (st.GetString() ?? "").ToLowerInvariant() : "";
            string tier = o.TryGetProperty("rateLimitTier", out var rt) ? (rt.GetString() ?? "").ToLowerInvariant() : "";
            if (type == "max" || tier.Contains("max"))
                return tier.Contains("20x") ? "Max 20x · 200 $" : tier.Contains("5x") ? "Max 5x · 100 $" : "Max";
            if (type == "pro") return "Pro · 20 $";
            if (type == "team") return "Team";
            if (type == "enterprise") return "Enterprise";
            if (type == "free") return "Free";
            return type.Length > 0 ? char.ToUpperInvariant(type[0]) + type[1..] : "";
        }
        catch { return ""; }
    }

    public static string ConfigDir(Account a) =>
        string.IsNullOrEmpty(a.Dir) ? Path.Combine(UserHome, ".claude") : a.Dir;

    public static (bool loggedIn, string email) ReadStatus(Account a)
    {
        string dir = ConfigDir(a);
        string json = string.IsNullOrEmpty(a.Dir) ? Path.Combine(UserHome, ".claude.json") : Path.Combine(dir, ".claude.json");
        string email = null;
        try
        {
            if (File.Exists(json))
            {
                var m = Regex.Match(File.ReadAllText(json), "\"emailAddress\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) email = m.Groups[1].Value;
            }
        }
        catch { }
        // Angemeldet = die CLI hat wirklich ein Token (claudeAiOauth) oder einen API-Schlüssel gespeichert.
        // Die E-Mail in .claude.json allein beweist nichts (kann aus der Umgebung übernommen sein).
        bool creds = false;
        try
        {
            var cf = Path.Combine(dir, ".credentials.json");
            if (File.Exists(cf))
            {
                var raw = File.ReadAllText(cf);
                creds = raw.Contains("\"claudeAiOauth\"") && raw.Contains("\"accessToken\"");
            }
        }
        catch { }
        return (creds, creds ? email : null);
    }

    public static string FindClaude(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        var cands = new[]
        {
            Path.Combine(UserHome, ".local", "bin", "claude.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd"),
        };
        foreach (var c in cands) if (File.Exists(c)) return c;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var n in new[] { "claude.exe", "claude.cmd" })
            {
                try { var p = Path.Combine(dir.Trim('"'), n); if (File.Exists(p)) return p; } catch { }
            }
        }
        return null;
    }

    public static string Slug(string name)
    {
        var s = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return s.Length == 0 ? "konto" : s;
    }

    /// <summary>Legt den Konto-Ordner an; optional werden Skills/Befehle/Agents (Verknüpfung) und CLAUDE.md (Kopie) übernommen.</summary>
    public static void InitDir(string dir, bool share)
    {
        Directory.CreateDirectory(dir);
        if (!share) return;
        var main = Path.Combine(UserHome, ".claude");
        foreach (var n in new[] { "skills", "commands", "agents" })
        {
            var src = Path.Combine(main, n); var dst = Path.Combine(dir, n);
            if (Directory.Exists(src) && !Directory.Exists(dst))
            {
                try
                {
                    var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{dst}\" \"{src}\"")
                    { CreateNoWindow = true, UseShellExecute = false };
                    Process.Start(psi)?.WaitForExit(5000);
                }
                catch { }
            }
        }
        var md = Path.Combine(main, "CLAUDE.md");
        var mdDst = Path.Combine(dir, "CLAUDE.md");
        if (File.Exists(md) && !File.Exists(mdDst)) { try { File.Copy(md, mdDst); } catch { } }
    }
}

public static class Launcher
{
    static string Q(string s) => s.Replace("'", "''");

    /// <summary>Startet claude in einem eigenen Terminalfenster mit dem Konto-Ordner des Kontos.</summary>
    /// <summary>Umgebung für eine eingebettete Sitzung (ohne Reste einer fremden Claude-Sitzung).</summary>
    public static Dictionary<string, string> BuildEnv(Account acc, bool priv)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables()) env[(string)e.Key] = (string)e.Value;
        bool inClaude = env.ContainsKey("CLAUDE_CODE_ENTRYPOINT") || env.ContainsKey("CLAUDECODE");
        foreach (var k in env.Keys.ToList())
        {
            bool drop = (k.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase) && !k.Equals("CLAUDE_CODE_GIT_BASH_PATH", StringComparison.OrdinalIgnoreCase))
                        || k.StartsWith("CLAUDE_AGENT_", StringComparison.OrdinalIgnoreCase) || k.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase)
                        || (inClaude && (k.Equals("ANTHROPIC_BASE_URL", StringComparison.OrdinalIgnoreCase) || k.Equals("ANTHROPIC_AUTH_TOKEN", StringComparison.OrdinalIgnoreCase) || k.Equals("ANTHROPIC_API_KEY", StringComparison.OrdinalIgnoreCase)));
            if (drop) env.Remove(k);
        }
        env.Remove("CLAUDE_CONFIG_DIR"); env.Remove("BROWSER");
        if (!string.IsNullOrEmpty(acc.Dir)) env["CLAUDE_CONFIG_DIR"] = acc.Dir;
        var pb = priv ? PrivateBrowserCmd() : null;
        if (pb != null) env["BROWSER"] = pb;
        env["CCGUI_ACCOUNT"] = acc.Id;
        env["TERM"] = "xterm-256color"; env["COLORTERM"] = "truecolor";
        return env;
    }

    public static string BuildCommandLine(string exe, string args)
    {
        var a0 = (args ?? "").TrimStart();
        bool plain = a0.StartsWith("auth") || a0.StartsWith("--help") || a0.StartsWith("--version");
        if (!plain && File.Exists(LimitsService.SettingsPath)) a0 = $"--settings \"{LimitsService.SettingsPath}\" " + a0;
        args = string.IsNullOrWhiteSpace(a0) ? "" : " " + a0;
        return exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
            ? $"cmd.exe /d /s /c \"\"{exe}\"{args}\""
            : $"\"{exe}\"{args}";
    }

    public static string PrivateBrowserCmd()
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var cands = new (string exe, string flag)[]
        {
            (Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"), "--inprivate"),
            (Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"), "--inprivate"),
            (Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"), "--incognito"),
            (Path.Combine(local, @"Google\Chrome\Application\chrome.exe"), "--incognito"),
            (Path.Combine(pf, @"Mozilla Firefox\firefox.exe"), "-private-window"),
        };
        foreach (var (exe, flag) in cands)
        {
            if (!File.Exists(exe)) continue;
            Directory.CreateDirectory(Store.AppDir);
            var cmd = Path.Combine(Store.AppDir, "private-browser.cmd");
            File.WriteAllText(cmd, "@echo off\r\nset \"URL=%~1\"\r\nstart \"\" \"" + exe + "\" " + flag + " \"%URL%\"\r\n", Encoding.ASCII);
            return cmd;
        }
        return null;
    }

    public static void Run(AppConfig cfg, Account acc, string claudeExe, string workDir, string claudeArgs, string title, bool privateBrowser = false)
    {
        string pb = privateBrowser ? PrivateBrowserCmd() : null;
        var lines = new List<string>
        {
            $"$Host.UI.RawUI.WindowTitle='{Q(title)}'",
            string.IsNullOrEmpty(acc.Dir)
                ? "Remove-Item Env:CLAUDE_CONFIG_DIR -ErrorAction SilentlyContinue"
                : $"$env:CLAUDE_CONFIG_DIR='{Q(acc.Dir)}'",
            // Reste einer fremden Claude-Sitzung entfernen (sonst übernimmt die CLI deren Konto)
            "Get-ChildItem Env: | Where-Object { $_.Name -match '^(CLAUDE_CODE_|CLAUDE_AGENT_|CLAUDECODE$)' -and $_.Name -ne 'CLAUDE_CODE_GIT_BASH_PATH' } | ForEach-Object { Remove-Item -LiteralPath (\"Env:\" + $_.Name) -ErrorAction SilentlyContinue }",
            pb != null ? $"$env:BROWSER='{Q(pb)}'" : "Remove-Item Env:BROWSER -ErrorAction SilentlyContinue",
            $"Set-Location -LiteralPath '{Q(workDir)}'",
            $"& '{Q(claudeExe)}' {claudeArgs}",
        };
        string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(string.Join("\r\n", lines)));
        string safeTitle = title.Replace("\"", "");

        if (cfg.Terminal == "wt")
        {
            try
            {
                var psi = new ProcessStartInfo("wt.exe",
                    $"-w new new-tab --title \"{safeTitle}\" --tabColor \"{acc.Color}\" --suppressApplicationTitle " +
                    $"powershell.exe -NoExit -NoProfile -EncodedCommand {enc}")
                { UseShellExecute = false };
                Process.Start(psi);
                return;
            }
            catch { /* Windows Terminal fehlt -> PowerShell-Fenster */ }
        }
        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoExit -NoProfile -EncodedCommand {enc}")
        { UseShellExecute = true, WorkingDirectory = workDir });
    }
}

public class AccountVM : INotifyPropertyChanged
{
    public Account Model { get; }
    public bool LoggedIn { get; private set; }
    public string Email { get; private set; }
    public AccountVM(Account a) { Model = a; }

    public string Name => Model.Name;
    public string Initial => string.IsNullOrEmpty(Model.Name) ? "?" : Model.Name[..1].ToUpperInvariant();
    public Brush ColorBrush => Palette.Brush(Model.Color);
    public string Plan { get; set; } = "";
    public Visibility PlanVis => LoggedIn && Plan.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public bool HasImage => !string.IsNullOrEmpty(Model.Image) && File.Exists(Model.Image);
    public Visibility ImgVis => HasImage ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LetterVis => HasImage ? Visibility.Collapsed : Visibility.Visible;
    public Brush ImgBrush => HasImage ? Avatars.Brush(Model.Image) : null;
    public string StatusText => LoggedIn ? "✓ " + (Email ?? "angemeldet") : "nicht angemeldet – „Anmelden“ klicken";
    public string UsageText { get; set; } = "";
    public string Note { get; set; } = "";
    public bool HasPct { get; set; }
    public double Pct { get; set; }
    public string PctTip { get; set; } = "";
    public string PctLabel { get; set; } = "vs. Rekord";
    public bool HasLimits { get; set; }
    public double L5 { get; set; }
    public double L7 { get; set; }
    public bool Has5 { get; set; }
    public bool Has7 { get; set; }
    public string LimTip { get; set; } = "";
    public string L5Info { get; set; } = "";
    public string L7Info { get; set; } = "";
    public string CostTip { get; set; } = "";
    public string L5Text => Has5 ? $"{L5:0} %" : "–";
    public string L7Text => Has7 ? $"{L7:0} %" : "–";
    static System.Windows.GridLength Fill(double p) => new(Math.Max(0.0001, Math.Min(100, p)), System.Windows.GridUnitType.Star);
    static System.Windows.GridLength Rest(double p) => new(Math.Max(0.0001, 100 - Math.Min(100, p)), System.Windows.GridUnitType.Star);
    public System.Windows.GridLength Fill5 => Fill(Has5 ? L5 : 0);
    public System.Windows.GridLength Rest5 => Rest(Has5 ? L5 : 0);
    public System.Windows.GridLength Fill7 => Fill(Has7 ? L7 : 0);
    public System.Windows.GridLength Rest7 => Rest(Has7 ? L7 : 0);
    static Brush LimBrush(double p) => Palette.Ui(p >= 90 ? "#E5637E" : p >= 70 ? "#E5B84B" : "#D97757");
    public Brush Bar5 => Has5 ? LimBrush(L5) : Palette.Ui("#5A5753");
    public Brush Bar7 => Has7 ? LimBrush(L7) : Palette.Ui("#5A5753");
    public Visibility LimVis => Visibility.Visible;
    public string PctText => HasPct ? $"{Pct:0} %" : "";
    public System.Windows.GridLength FillStar => new(Math.Max(0.0001, Pct), System.Windows.GridUnitType.Star);
    public System.Windows.GridLength RestStar => new(Math.Max(0.0001, 100 - Pct), System.Windows.GridUnitType.Star);
    public Visibility PctVis => Visibility.Collapsed;
    public Visibility UsageOnlyVis => Visibility.Collapsed;
    public Visibility NoteVis => string.IsNullOrEmpty(Note) ? Visibility.Collapsed : Visibility.Visible;
    public static bool Compact;
    public Visibility UsageVis => Compact || string.IsNullOrEmpty(UsageText) ? Visibility.Collapsed : Visibility.Visible;
    public Brush StatusBrush => Palette.Ui(LoggedIn ? "#7FD39B" : "#E0A458");

    public void SetStatus(bool loggedIn, string email)
    {
        LoggedIn = loggedIn; Email = email; Changed();
    }
    public void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    public event PropertyChangedEventHandler PropertyChanged;
}

public class ProjectVM
{
    public string Path { get; set; }
    public bool Pinned { get; set; }
    public string Sessions { get; set; } = "";
    public string Tokens { get; set; } = "";
    public string Ago { get; set; } = "";
    public string Group { get; set; } = "Zuletzt benutzt";
    public bool Exists { get; set; } = true;
    public double Fade => Exists ? 1.0 : 0.45;
    public string Leaf { get { var l = System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')); return string.IsNullOrEmpty(l) ? Path : l; } }
    public double Share { get; set; }
    public string SessText { get; set; } = "";
    public string CostText { get; set; } = "";
    public string Initial => Leaf.Length > 0 ? Leaf.Substring(0, 1).ToUpperInvariant() : "?";
    public Brush TileBrush { get { int h = 0; foreach (var c in Path.ToLowerInvariant()) h = h * 31 + c; return Palette.Brush(Tiles[Math.Abs(h) % Tiles.Length]); } }
    static readonly string[] Tiles = { "#D97757", "#C4684A", "#B9825F", "#9C7A5F", "#8A7F73", "#A06A55" };
    public System.Windows.GridLength FillStar => new(Math.Max(0.0001, Share), System.Windows.GridUnitType.Star);
    public System.Windows.GridLength RestStar => new(Math.Max(0.0001, 100 - Share), System.Windows.GridUnitType.Star);
    public string PinGlyph => Pinned ? "★" : "☆";
    public Brush PinBrush => Palette.Ui(Pinned ? "#E5B84B" : "#6A6A75");
}

public static class Dwm
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    /// <summary>Dunkle Titelleiste.</summary>
    public static void Dark(Window w)
    {
        w.SourceInitialized += (_, _) =>
        {
            Refresh(w);
        };
    }
    public static void Refresh(Window w)
    {
        int on = Theme.IsLight ? 0 : 1; var h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) return;
        DwmSetWindowAttribute(h, 20, ref on, 4);
        DwmSetWindowAttribute(h, 19, ref on, 4);
    }
}

public static class Avatars
{
    static string Dir => Path.Combine(Store.AppDir, "avatars");

    static System.Windows.Media.Imaging.BitmapSource Load(string path, int maxPx)
    {
        var bi = new System.Windows.Media.Imaging.BitmapImage();
        bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        bi.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
        bi.DecodePixelWidth = maxPx; bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
        return bi;
    }

    /// <summary>Schneidet leere/weiße Ränder ab, macht das Bild quadratisch und skaliert es scharf auf size×size.</summary>
    static System.Windows.Media.Imaging.BitmapSource Fit(System.Windows.Media.Imaging.BitmapSource src, int size)
    {
        var conv = new System.Windows.Media.Imaging.FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
        var px = new byte[stride * h]; conv.CopyPixels(px, stride, 0);
        bool hasAlpha = false;
        for (int i = 3; i < px.Length; i += 4) if (px[i] < 250) { hasAlpha = true; break; }
        byte bb = px[0], bg = px[1], br = px[2];
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * stride + x * 4;
                bool content = hasAlpha ? px[i + 3] > 24
                    : Math.Abs(px[i] - bb) + Math.Abs(px[i + 1] - bg) + Math.Abs(px[i + 2] - br) > 48;
                if (!content) continue;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
        if (x1 < x0 || y1 < y0) { x0 = 0; y0 = 0; x1 = w - 1; y1 = h - 1; }
        int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
        var crop = new System.Windows.Media.Imaging.CroppedBitmap(conv, new Int32Rect(x0, y0, cw, ch));
        double side = Math.Max(cw, ch) * 1.02;           // 4 % Rand rundum
        double scale = size / side;
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
        {
            if (!hasAlpha) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(br, bg, bb)), null, new Rect(0, 0, size, size));
            dc.DrawImage(crop, new Rect((size - cw * scale) / 2, (size - ch * scale) / 2, cw * scale, ch * scale));
        }
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv); rtb.Freeze();
        return rtb;
    }

    /// <summary>Bild für den Editor: Ränder abgeschnitten, quadratisch, bis 1024 px.</summary>
    public static System.Windows.Media.Imaging.BitmapSource Prepare(string path) => Fit(Load(path, 2048), 1024);
    public static System.Windows.Media.Imaging.BitmapSource LoadRaw(string path) => Load(path, 1024);

    /// <summary>Übernimmt eine fertig zugeschnittene PNG-Datei in den App-Ordner.</summary>
    public static string Adopt(string accountId, string readyPng)
    {
        Directory.CreateDirectory(Dir);
        var dest = Path.Combine(Dir, accountId + "-" + DateTime.Now.Ticks + "-z.png");
        File.Copy(readyPng, dest, true);
        try { File.Delete(readyPng); } catch { }
        return dest;
    }

    public static Brush Brush(string path)
    {
        try
        {
            var src = Load(path, 1024);
            var b = new ImageBrush(path.EndsWith("-z.png", StringComparison.OrdinalIgnoreCase) ? src : Fit(src, 256)) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            b.Freeze(); return b;
        }
        catch { return null; }
    }

    /// <summary>Speichert das gewählte Bild zugeschnitten und scharf (512 px) als PNG im App-Ordner.</summary>
    public static string Save(string accountId, string source)
    {
        Directory.CreateDirectory(Dir);
        var img = Fit(Load(source, 1024), 512);
        var dest = Path.Combine(Dir, accountId + "-" + DateTime.Now.Ticks + ".png");
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
        using (var fs = File.Create(dest)) enc.Save(fs);
        return dest;
    }

    public static void Delete(string path)
    {
        try { if (!string.IsNullOrEmpty(path) && path.StartsWith(Dir, StringComparison.OrdinalIgnoreCase)) File.Delete(path); } catch { }
    }
}