using System.Globalization;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Eine Empfehlung für die Kopfzeile. Kind: go (jetzt nutzen), push (viel arbeiten), warn (bremsen/voll), info.</summary>
public record Tip(string Kind, string Title, string Text);

/// <summary>
/// Leitet aus den echten Plan-Limits (5 Stunden, Woche) und deren Reset-Zeiten ab, welches Konto jetzt sinnvoll ist
/// und wann sich viel Arbeit lohnt. Reine Rechnung, keine Schätzung von Preisen: nur Prozente und Zeitpunkte.
/// </summary>
public static class Advisor
{
    const double Enough = 15;          // ab so viel freiem Anteil gilt ein Konto als "nutzbar"
    static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    sealed class Row
    {
        public string Name = "";
        public double Free5, FreeW;               // freier Anteil in Prozent
        public double Used5, UsedW;
        public DateTime? Reset5, ResetW;           // null = Fenster abgelaufen oder unbekannt
        public bool Has5, HasW;
        public double Score => Math.Min(Has5 ? Free5 : 100, HasW ? FreeW : 100);
    }

    public static string Span(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return "unter 1 Min.";
        if (t.TotalHours < 1) return $"{(int)t.TotalMinutes} Min.";
        if (t.TotalHours < 24) { int h = (int)t.TotalHours, m = t.Minutes; return m == 0 ? $"{h} Std." : $"{h} Std. {m} Min."; }
        int d = (int)t.TotalDays, hh = t.Hours;
        return (d == 1 ? "1 Tag" : $"{d} Tage") + (hh > 0 ? $" {hh} Std." : "");
    }

    /// <summary>Kurzform für enge Stellen: "35 Min.", "1:20 h", "2 T. 3 h".</summary>
    public static string Short(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return "<1 Min.";
        if (t.TotalHours < 1) return $"{(int)t.TotalMinutes} Min.";
        if (t.TotalHours < 24) return $"{(int)Math.Ceiling(t.TotalHours)} h";
        return $"{(int)t.TotalDays} T.";
    }

    static string At(DateTime d, DateTime now) =>
        d.Date == now.Date ? d.ToString("HH:mm", De) : d.ToString("ddd HH:mm", De);

    public static List<Tip> Build(IEnumerable<(string name, LimitInfo li)> accounts, DateTime now)
    {
        var rows = new List<Row>();
        foreach (var (name, li) in accounts)
        {
            if (li == null || (li.Five == null && li.Seven == null)) continue;
            var r = new Row { Name = name };
            if (li.Five != null)
            {
                r.Has5 = true;
                bool ok = li.Five.Resets > now;                       // abgelaufenes Fenster = wieder frei
                r.Used5 = ok ? li.Five.Pct : 0; r.Free5 = 100 - r.Used5; r.Reset5 = ok ? li.Five.Resets : null;
            }
            if (li.Seven != null)
            {
                r.HasW = true;
                bool ok = li.Seven.Resets > now;
                r.UsedW = ok ? li.Seven.Pct : 0; r.FreeW = 100 - r.UsedW; r.ResetW = ok ? li.Seven.Resets : null;
            }
            rows.Add(r);
        }
        var tips = new List<Tip>();
        if (rows.Count == 0)
            return new List<Tip> { new("info", "Noch keine Limit-Werte", "Sie erscheinen nach der ersten Antwort einer Sitzung oder beim nächsten automatischen Abruf.") };

        // 1) Welches Konto jetzt?
        var best = rows.OrderByDescending(r => r.Score).ThenByDescending(r => r.FreeW).First();
        if (best.Score >= Enough)
        {
            var others = rows.Where(r => r != best && r.Score >= Enough).OrderByDescending(r => r.Score).ToList();
            string detail = $"{Part(best.Has5, $"{best.Free5:0} % im 5-Std.-Fenster")}{(best.Has5 && best.HasW ? " und " : "")}{Part(best.HasW, $"{best.FreeW:0} % in der Woche")} frei";
            string more = others.Count > 0 ? $". Danach: {string.Join(", ", others.Select(o => $"{o.Name} ({o.Score:0} %)"))}" : "";
            tips.Add(new("go", rows.Count > 1 ? $"Jetzt nutzen: {best.Name}" : $"Frei: {best.Name}", detail + more));
        }
        else
        {
            // Wann ist das erste Konto wieder nutzbar?
            DateTime? soonest = null; string who = "";
            foreach (var r in rows)
            {
                DateTime t = now;
                if (r.Has5 && r.Free5 < Enough && r.Reset5 is { } a) t = a;
                if (r.HasW && r.FreeW < Enough && r.ResetW is { } b && b > t) t = b;
                if (soonest == null || t < soonest) { soonest = t; who = r.Name; }
            }
            tips.Add(new("warn", "Alle Konten fast voll",
                soonest is { } s ? $"{who} ist ab {At(s, now)} wieder frei (in {Span(s - now)})." : "Warte auf den nächsten Reset."));
        }

        // 2) Wochenplanung je Konto: viel arbeiten oder bremsen
        foreach (var r in rows.OrderByDescending(r => r.FreeW))
        {
            if (!r.HasW || r.ResetW is not { } reset) continue;
            var left = reset - now; double days = left.TotalDays;
            if (days <= 2 && r.FreeW >= 25)
            {
                tips.Add(new("push", days <= 1 ? $"Jetzt viel arbeiten: {r.Name}" : $"Bald viel arbeiten: {r.Name}",
                    $"Noch {r.FreeW:0} % der Woche frei, Wochen-Reset in {Span(left)} ({At(reset, now)}). Was bis dahin nicht genutzt wird, verfällt."));
                continue;
            }
            double elapsed = 7 - days;                                // Tage seit dem letzten Reset
            if (elapsed >= 1 && r.UsedW > 0)
            {
                double perDay = r.UsedW / elapsed, daysToEmpty = r.FreeW / perDay;
                if (daysToEmpty < days - 0.25 && r.FreeW < 50 && best.Score >= Enough)
                    tips.Add(new("warn", $"Bremsen: {r.Name}",
                        $"Bei dem bisherigen Tempo ({perDay:0} % pro Tag) ist die Woche in etwa {Span(TimeSpan.FromDays(daysToEmpty))} voll, der Reset kommt aber erst in {Span(left)}"));
                else if (days <= 4 && r.UsedW / elapsed * 7 < 60)
                    tips.Add(new("push", $"Luft nach oben: {r.Name}",
                        $"Erst {r.UsedW:0} % der Woche genutzt, Reset in {Span(left)}. Du kannst deutlich mehr arbeiten."));
            }
        }

        // 3) 5-Stunden-Fenster fast voll
        foreach (var r in rows)
            if (r.Has5 && r.Used5 >= 75 && r.Reset5 is { } r5)
                tips.Add(new("warn", $"{r.Name}: 5-Std.-Limit {r.Used5:0} % voll", $"Reset um {At(r5, now)} (in {Span(r5 - now)})."));

        // 4) Alle Reset-Zeiten auf einen Blick
        var parts = rows.Select(r =>
        {
            var p = new List<string>();
            if (r.Reset5 is { } a) p.Add($"5 Std. {At(a, now)}");
            if (r.ResetW is { } b) p.Add($"Woche {At(b, now)}");
            return p.Count > 0 ? $"{r.Name}: {string.Join(", ", p)}" : null;
        }).Where(x => x != null).ToList();
        if (parts.Count > 0) tips.Add(new("info", "Resets", string.Join("   ·   ", parts)));

        return tips.Take(4).ToList();
    }

    static string Part(bool on, string s) => on ? s : "";
}
