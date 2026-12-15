using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Zusammenfassung einer Sitzungsdatei (*.jsonl) – wird zwischengespeichert, damit nur Neues eingelesen wird.</summary>
public class FileStat
{
    public string File { get; set; } = "";
    public long Size { get; set; }
    public long MTicks { get; set; }
    public string Cwd { get; set; } = "";
    public string Session { get; set; } = "";
    public DateTime First { get; set; }
    public DateTime Last { get; set; }
    /// <summary>Tag (yyyy-MM-dd) -> [Nachrichten, Eingabe, Ausgabe, Cache gelesen, Cache geschrieben]</summary>
    public Dictionary<string, long[]> Days { get; set; } = new();
    public Dictionary<string, long> Models { get; set; } = new();
}

public class UsageData
{
    public DateTime Scanned { get; set; }
    public List<FileStat> Files { get; set; } = new();
}

public static class Pricing
{
    /// <summary>Grober Euro-Kurs für die Anzeige (Schätzung).</summary>
    public static double EurPerUsd = 0.92;
    /// <summary>API-Listenpreis in Dollar je Million Tokens (Eingabe, Ausgabe) – Schätzung nach Modellfamilie.</summary>
    static (double i, double o) Rate(string model)
    {
        var m = (model ?? "").ToLowerInvariant();
        if (m.Contains("synthetic") || m.Length == 0) return (0, 0);
        if (m.Contains("haiku")) return m.Contains("3-5") ? (0.8, 4) : m.Contains("haiku-3") || m.Contains("3-haiku") ? (0.25, 1.25) : (1, 5);
        if (m.Contains("opus"))
            return m.Contains("opus-4-5") || m.Contains("opus-4-6") || m.Contains("opus-4-7") || m.Contains("opus-5") ? (5, 25) : (15, 75);
        if (m.Contains("fable")) return (5, 25);
        return (3, 15);
    }
    /// <summary>Kosten einer Nachricht in Mikro-Dollar.</summary>
    public static long Micro(string model, long inp, long outp, long cacheRead, long cacheWrite)
    {
        var (i, o) = Rate(model);
        double usd = (inp * i + outp * o + cacheRead * i * 0.1 + cacheWrite * i * 1.25) / 1_000_000.0;
        return (long)(usd * 1_000_000);
    }
    public static string Dollar(long micro) { double v = micro / 1_000_000.0; return "≈ " + (v >= 100 ? v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) : v.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))) + " $"; }
    public static string Euro(long micro) { double v = micro / 1_000_000.0 * EurPerUsd; return "≈ " + (v >= 100 ? v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) : v.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))) + " €"; }
    public static string Short(long micro)
    {
        double usd = micro / 1_000_000.0;
        return "≈ " + (usd >= 100 ? usd.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) : usd.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))) + " $";
    }
    public static string Money(long micro)
    {
        double usd = micro / 1_000_000.0;
        string F(double v) => v >= 100 ? v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) : v.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
        return $"≈ {F(usd)} $ · {F(usd * EurPerUsd)} €";
    }
}

public class Totals
{
    public long Msgs, In, Out, CacheRead, CacheWrite, Cost; public int Sessions;
    /// <summary>"Echte" Tokens ohne Cache-Lesen (das wird billiger/anders gewertet).</summary>
    public long Work => In + Out + CacheWrite;
    public void Add(long[] d) { Msgs += d[0]; In += d[1]; Out += d[2]; CacheRead += d[3]; CacheWrite += d[4]; if (d.Length > 5) Cost += d[5]; }
}

public class ProjectUsage
{
    public string Path = ""; public int Sessions; public DateTime Last; public long Work, Cost;
}

public class Summary
{
    public Totals Today = new(), Week = new(), Month = new(), All = new();
    public List<(DateTime day, long work)> Days = new();
    public List<(string model, long msgs)> Models = new();
    public List<ProjectUsage> Projects = new();
    /// <summary>Tokens der stärksten 7-Tage-Spanne in der gesamten Historie.</summary>
    public long BestWeek;
    public double WeekPct => BestWeek <= 0 ? 0 : Math.Min(100, 100.0 * Week.Work / BestWeek);
}

public static class UsageService
{
    static string CachePath(Account a) => Path.Combine(Store.AppDir, $"usage-{a.Id}.json");

    public static UsageData LoadCache(Account a)
    {
        try { if (File.Exists(CachePath(a))) return JsonSerializer.Deserialize<UsageData>(File.ReadAllText(CachePath(a))) ?? new(); }
        catch { }
        return new UsageData();
    }

    static void SaveCache(Account a, UsageData d)
    {
        try { Directory.CreateDirectory(Store.AppDir); File.WriteAllText(CachePath(a), JsonSerializer.Serialize(d)); } catch { }
    }

    /// <summary>Liest alle Sitzungsprotokolle des Kontos ein (nur neue/geänderte Dateien).</summary>
    public static async Task<UsageData> Scan(Account a, IProgress<(int done, int total)> progress)
    {
        return await Task.Run(() =>
        {
            var old = LoadCache(a).Files.ToDictionary(f => f.File, StringComparer.OrdinalIgnoreCase);
            var root = Path.Combine(AccountService.ConfigDir(a), "projects");
            var result = new List<FileStat>();
            if (Directory.Exists(root))
            {
                var infos = new DirectoryInfo(root).EnumerateFiles("*.jsonl", SearchOption.AllDirectories).ToList();
                var todo = new List<FileInfo>();
                foreach (var fi in infos)
                {
                    if (old.TryGetValue(fi.FullName, out var c) && c.Size == fi.Length && c.MTicks == fi.LastWriteTimeUtc.Ticks && c.Days.Values.All(x => x.Length >= 6)) result.Add(c);
                    else todo.Add(fi);
                }
                int done = 0, total = todo.Count;
                progress?.Report((0, total));
                var bag = new System.Collections.Concurrent.ConcurrentBag<FileStat>();
                Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = 4 }, fi =>
                {
                    try { var s = ParseFile(fi); if (s != null) bag.Add(s); } catch { }
                    var n = Interlocked.Increment(ref done);
                    if (n % 5 == 0 || n == total) progress?.Report((n, total));
                });
                result.AddRange(bag);
            }
            var data = new UsageData { Scanned = DateTime.Now, Files = result };
            SaveCache(a, data);
            return data;
        });
    }

    static string Extract(string line, string key)
    {
        int i = line.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        var sb = new StringBuilder();
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '\\' && i + 1 < line.Length) { sb.Append(c).Append(line[i + 1]); i += 2; continue; }
            if (c == '"') break;
            sb.Append(c); i++;
        }
        return sb.ToString();
    }

    static long Num(string s, string key)
    {
        int i = s.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return 0;
        i += key.Length; long v = 0;
        while (i < s.Length && s[i] >= '0' && s[i] <= '9') { v = v * 10 + (s[i] - '0'); i++; }
        return v;
    }

    static FileStat ParseFile(FileInfo fi)
    {
        var st = new FileStat { File = fi.FullName, Size = fi.Length, MTicks = fi.LastWriteTimeUtc.Ticks, Session = Path.GetFileNameWithoutExtension(fi.Name) };
        var msgs = new Dictionary<string, (DateTime ts, string model, long[] u)>();
        DateTime first = DateTime.MaxValue, last = DateTime.MinValue;
        int anon = 0;
        using var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        using var sr = new StreamReader(fs, Encoding.UTF8, false, 1 << 16);
        string line;
        while ((line = sr.ReadLine()) != null)
        {
            if (st.Cwd.Length == 0)
            {
                var c = Extract(line, "\"cwd\":\"");
                if (!string.IsNullOrEmpty(c))
                {
                    try { st.Cwd = JsonSerializer.Deserialize<string>("\"" + c + "\"") ?? ""; } catch { }
                }
            }
            var tsText = Extract(line, "\"timestamp\":\"");
            DateTime ts = default;
            if (tsText != null && DateTime.TryParse(tsText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t))
            {
                ts = t.ToLocalTime();
                if (ts < first) first = ts; if (ts > last) last = ts;
            }
            int u = line.IndexOf("\"usage\":{", StringComparison.Ordinal);
            if (u < 0 || ts == default) continue;
            if (line.IndexOf("\"role\":\"assistant\"", StringComparison.Ordinal) < 0) continue;
            var win = line.Substring(u, Math.Min(900, line.Length - u));
            var vals = new[]
            {
                1L, Num(win, "\"input_tokens\":"), Num(win, "\"output_tokens\":"),
                Num(win, "\"cache_read_input_tokens\":"), Num(win, "\"cache_creation_input_tokens\":")
            };
            var id = Extract(line, "\"id\":\"msg_");
            id = id != null ? "msg_" + id : "anon" + (anon++);
            var model = Extract(line, "\"model\":\"") ?? "unbekannt";
            msgs[id] = (ts, model, vals);   // später = vollständiger (Ausgabe wächst)
        }
        if (first == DateTime.MaxValue) { first = fi.CreationTime; last = fi.LastWriteTime; }
        st.First = first; st.Last = last;
        foreach (var (ts, model, v) in msgs.Values)
        {
            var key = ts.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!st.Days.TryGetValue(key, out var d)) st.Days[key] = d = new long[6];
            for (int k = 0; k < 5; k++) d[k] += v[k];
            d[5] += Pricing.Micro(model, v[1], v[2], v[3], v[4]);
            st.Models[model] = st.Models.GetValueOrDefault(model) + 1;
        }
        return st;
    }

    public static Summary Summarize(UsageData data)
    {
        var s = new Summary();
        var today = DateTime.Today;
        var bySession = new HashSet<string>();
        var perDay = new Dictionary<DateTime, long>();
        var models = new Dictionary<string, long>();
        var projs = new Dictionary<string, ProjectUsage>(StringComparer.OrdinalIgnoreCase);
        var sessToday = new HashSet<string>(); var sessWeek = new HashSet<string>(); var sessMonth = new HashSet<string>();

        foreach (var f in data.Files)
        {
            if (f.Days.Count == 0 && string.IsNullOrEmpty(f.Cwd)) continue;
            s.All.Sessions++;
            foreach (var (k, d) in f.Days)
            {
                if (!DateTime.TryParseExact(k, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                s.All.Add(d);
                perDay[day] = perDay.GetValueOrDefault(day) + d[1] + d[2] + d[4];
                int age = (today - day).Days;
                if (age == 0) { s.Today.Add(d); sessToday.Add(f.File); }
                if (age < 7) { s.Week.Add(d); sessWeek.Add(f.File); }
                if (age < 30) { s.Month.Add(d); sessMonth.Add(f.File); }
            }
            foreach (var (m, n) in f.Models) models[m] = models.GetValueOrDefault(m) + n;
            if (!string.IsNullOrEmpty(f.Cwd))
            {
                if (!projs.TryGetValue(f.Cwd, out var p)) projs[f.Cwd] = p = new ProjectUsage { Path = f.Cwd };
                p.Sessions++; if (f.Last > p.Last) p.Last = f.Last;
                foreach (var d in f.Days.Values) { p.Work += d[1] + d[2] + d[4]; if (d.Length > 5) p.Cost += d[5]; }
            }
        }
        s.Today.Sessions = sessToday.Count; s.Week.Sessions = sessWeek.Count; s.Month.Sessions = sessMonth.Count;
        for (int i = 13; i >= 0; i--) { var day = today.AddDays(-i); s.Days.Add((day, perDay.GetValueOrDefault(day))); }
        foreach (var day in perDay.Keys)
        {
            long sum = 0;
            for (int k = 0; k < 7; k++) sum += perDay.GetValueOrDefault(day.AddDays(-k));
            if (sum > s.BestWeek) s.BestWeek = sum;
        }
        s.BestWeek = Math.Max(s.BestWeek, s.Week.Work);
        s.Models = models.OrderByDescending(m => m.Value).Select(m => (m.Key, m.Value)).ToList();
        s.Projects = projs.Values.OrderByDescending(p => p.Last).ToList();
        return s;
    }

    public static string Fmt(long n)
    {
        if (n >= 1_000_000_000) return (n / 1e9).ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) + " Mrd";
        if (n >= 1_000_000) return (n / 1e6).ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) + " Mio";
        if (n >= 1_000) return (n / 1e3).ToString("0", CultureInfo.GetCultureInfo("de-DE")) + " Tsd";
        return n.ToString();
    }

    public static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalMinutes < 2) return "gerade eben";
        if (d.TotalHours < 1) return $"vor {(int)d.TotalMinutes} Min.";
        if (t.Date == DateTime.Today) return $"heute {t:HH:mm}";
        if (t.Date == DateTime.Today.AddDays(-1)) return "gestern";
        if (d.TotalDays < 30) return $"vor {(int)d.TotalDays} Tagen";
        return t.ToString("dd.MM.yyyy");
    }
}
