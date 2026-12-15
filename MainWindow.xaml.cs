using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ClaudeCodeGraphicalCLI;

public partial class MainWindow : Window
{
    readonly AppConfig cfg;
    readonly ObservableCollection<AccountVM> accs = new();
    readonly ObservableCollection<ProjectVM> projs = new();
    readonly Dictionary<string, Summary> sums = new();
    readonly Dictionary<string, DateTime> scanned = new();
    string scanText = "";
    TextBlock lblScan;
    bool suppress, scanning;
    System.Windows.Threading.DispatcherTimer probeTimer;

    /// <summary>Übernimmt Einstellungen, die sofort wirken sollen (Abruf-Takt, Euro-Kurs, Schriftgröße, Design).</summary>
    void ApplyCfg()
    {
        Pricing.EurPerUsd = cfg.EurRate is > 0.1 and < 10 ? cfg.EurRate : 0.92;
        if (probeTimer != null)
        {
            probeTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(cfg.ProbeMinutes, 1, 120));
            if (cfg.ProbeOn) probeTimer.Start(); else probeTimer.Stop();
        }
        foreach (var t in sessions) t.View.SetFontSize(cfg.TermFont);
        Dwm.Refresh(this);
        AccountVM.Compact = cfg.Compact;
        foreach (var v in accs) { UpdateUsageText(v); v.Changed(); }
        RebuildProjects(true);
        UpdatePreview();
        StyleChips();
        UpdateAdvice();
        if (pageUsage.Visibility == Visibility.Visible) BuildUsagePage();
    }

    public MainWindow()
    {
        InitializeComponent();
        LimitsService.Ensure();
        { var ta = Environment.GetCommandLineArgs(); int td = Array.IndexOf(ta, "--test-dialog");
          if (td > 0 && td + 1 < ta.Length) ContentRendered += (_, _) => { var d = new AccountDialog(this, cfg.Accounts.Last()); d.TestLoad(ta[td + 1], 2.2); d.Show();
              var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
              tm.Tick += (_, _) => { tm.Stop(); var el = (FrameworkElement)d.Content; var r = new System.Windows.Media.Imaging.RenderTargetBitmap((int)d.ActualWidth, (int)d.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); r.Render(d);
                  var en = new System.Windows.Media.Imaging.PngBitmapEncoder(); en.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r)); using (var fs = File.Create(Path.Combine(Path.GetTempPath(), "dialog.png"))) en.Save(fs); Application.Current.Shutdown(); };
              tm.Start(); }; }
        { var sa = Environment.GetCommandLineArgs(); int sx = Array.IndexOf(sa, "--test-settings");
          if (sx > 0 && sx + 1 < sa.Length) ContentRendered += (_, _) => { var d = new SettingsWindow(this, cfg); d.Show();
              var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
              tm.Tick += (_, _) => { tm.Stop(); var r = new System.Windows.Media.Imaging.RenderTargetBitmap((int)d.ActualWidth, (int)d.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); r.Render(d);
                  var en = new System.Windows.Media.Imaging.PngBitmapEncoder(); en.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r)); using (var fs = File.Create(sa[sx + 1])) en.Save(fs); Application.Current.Shutdown(); };
              tm.Start(); }; }
        // Alle 2 s nur prüfen, ob eine Limit-Datei neu geschrieben wurde; dann sofort anzeigen. Zusätzlich alle 20 s (Countdown, Fenster-Ablauf).
        var lastStamp = new Dictionary<string, DateTime>(); int lastFull = 0;
        var limTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        limTimer.Tick += (_, _) =>
        {
            bool full = ++lastFull >= 10; if (full) lastFull = 0;
            foreach (var vm in accs.ToList())
            {
                DateTime t = DateTime.MinValue;
                try { var fp = LimitsService.FilePath(vm.Model.Id); if (File.Exists(fp)) t = File.GetLastWriteTimeUtc(fp); } catch { }
                bool changed = !lastStamp.TryGetValue(vm.Model.Id, out var old) || old != t;
                if (changed || full) { lastStamp[vm.Model.Id] = t; ApplyLimits(vm); }
            }
        };
        limTimer.Start();
        probeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        probeTimer.Tick += (_, _) => _ = ProbeLimits();
        probeTimer.Start();
        Loaded += async (_, _) => { await Task.Delay(5000); await ProbeLimits(); };
        Dwm.Dark(this);
        cfg = Store.Load();
        Pricing.EurPerUsd = cfg.EurRate is > 0.1 and < 10 ? cfg.EurRate : 0.92;
        AccountVM.Compact = cfg.Compact;
        if (!cfg.ProbeOn) probeTimer.Stop(); else probeTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(cfg.ProbeMinutes, 1, 120));
        Theme.Changed += () => Dispatcher.Invoke(ApplyCfg);
        lstAcc.ItemsSource = accs;
        var projView = System.Windows.Data.CollectionViewSource.GetDefaultView(projs);
        projView.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription("Group"));
        lstProj.ItemsSource = projView;
        chkPrivate.IsChecked = cfg.PrivateLogin;

        SetChecked(pnlSession, cfg.Session);
        SetChecked(pnlModel, cfg.Model);
        SetChecked(pnlPerm, cfg.Perm == "bypass" ? "def" : cfg.Perm);   // riskanten Modus nie vorauswählen

        suppress = true;
        foreach (var a in cfg.Accounts)
        {
            { var tia = Environment.GetCommandLineArgs(); int tk = Array.IndexOf(tia, "--test-image"); if (tk > 0 && tk + 1 < tia.Length && a.Name == "Mugler") a.Image = tia[tk + 1]; }
            accs.Add(new AccountVM(a));
            var cache = UsageService.LoadCache(a);
            if (cache.Files.Count > 0) { sums[a.Id] = UsageService.Summarize(cache); scanned[a.Id] = cache.Scanned; }
        }
        lstAcc.SelectedItem = accs.FirstOrDefault(v => v.Model.Id == cfg.Last) ?? accs.FirstOrDefault();
        suppress = false;
        foreach (var v in accs) UpdateUsageText(v);
        OnAccountChanged();

        Activated += (_, _) => RefreshStatus();
        Closing += (_, e) => { if (!ConfirmCloseSessions()) { e.Cancel = true; return; } SaveAll(); };
        Loaded += (_, _) => { RefreshStatus(); _ = ScanAll(); };

        var args = Environment.GetCommandLineArgs();
        int ti = Array.IndexOf(args, "--tab");
        if ((ti > 0 && ti + 1 < args.Length && args[ti + 1] == "usage") || cfg.StartOnUsage) { tabUsage.IsChecked = true; Tab_Click(null, null); }
        int thi = Array.IndexOf(args, "--theme");
        if (thi > 0 && thi + 1 < args.Length) { cfg.Theme = args[thi + 1]; Theme.Apply(cfg.Theme); }
        int di = Array.IndexOf(args, "--demo");
        if (di > 0 && di + 1 < args.Length)
            Loaded += (_, _) => RunClaude(Cur ?? cfg.Accounts[0], AccountService.UserHome, args[di + 1], "Demo", "claude");
        int si = Array.IndexOf(args, "--snapshot");
        if (si > 0 && si + 1 < args.Length)
        {
            var target = args[si + 1];
            int wi = Array.IndexOf(args, "--wait");
            int wait = wi > 0 && wi + 1 < args.Length ? int.Parse(args[wi + 1]) : 2;
            ContentRendered += async (_, _) =>
            {
                for (int i = 0; i < wait * 2 && (i < 4 || scanning); i++) await Task.Delay(500);
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(this);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using (var fs = File.Create(target)) enc.Save(fs);
                Application.Current.Shutdown();
            };
        }
    }

    // ------------------------------------------------------------ Hilfen
    Account Cur => (lstAcc.SelectedItem as AccountVM)?.Model;
    AccountVM CurVM => lstAcc.SelectedItem as AccountVM;
    Summary CurSum => Cur != null && sums.TryGetValue(Cur.Id, out var s) ? s : null;

    static string Sel(Panel p) =>
        p.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

    static void SetChecked(Panel p, string tag)
    {
        foreach (var r in p.Children.OfType<RadioButton>())
            if ((string)r.Tag == tag) { r.IsChecked = true; return; }
    }

    void SaveAll()
    {
        if (Cur != null) cfg.Last = Cur.Id;
        cfg.Session = Sel(pnlSession) ?? "new";
        cfg.Model = Sel(pnlModel) ?? "def";
        cfg.Perm = Sel(pnlPerm) ?? "def";
        cfg.PrivateLogin = chkPrivate.IsChecked == true;
        Store.Save(cfg);
    }

    void Status(string s) => txtStatus.Text = s;

    async void RefreshStatus()
    {
        foreach (var vm in accs.ToList())
        {
            var (ok, mail) = await Task.Run(() => AccountService.ReadStatus(vm.Model));
            vm.SetStatus(ok, mail);
            vm.Plan = ok ? await Task.Run(() => AccountService.ReadPlan(vm.Model)) : "";
        }
        // gleiche Anmeldung in mehreren Konten?
        foreach (var vm in accs)
        {
            var same = accs.Where(o => o != vm && vm.Email != null && string.Equals(o.Email, vm.Email, StringComparison.OrdinalIgnoreCase)).ToList();
            vm.Note = same.Count == 0 ? "" : "⚠ gleiche Anmeldung wie „" + string.Join("“, „", same.Select(o => o.Name)) + "“";
            vm.Changed();
        }
        if (accs.Any(v => v.Note.Length > 0))
            Status("Zwei Konten sind mit derselben Anmeldung eingeloggt. Für ein anderes Konto: Abmelden, dann „Anmelden“ mit Haken „privat“.");
    }

    bool probing;
    async Task ProbeLimits()
    {
        if (probing || !cfg.ProbeOn || cfg.Mode != "embed") return;
        var exe = AccountService.FindClaude(cfg.ClaudePath); if (exe == null) return;
        probing = true;
        try
        {
            foreach (var vm in accs.ToList())
            {
                if (!vm.LoggedIn) continue;
                if (sessions.Any(s => s.Acc.Id == vm.Model.Id && s.Kind != "login")) continue; // laufende Sitzung liefert die Werte selbst
                var old = txtStatus.Text;
                Status($"Aktualisiere Limits für „{vm.Model.Name}“ …");
                await LimitProbe.Run(vm.Model, exe);
                ApplyLimits(vm);
                if (txtStatus.Text.StartsWith("Aktualisiere Limits")) Status("");
            }
        }
        finally { probing = false; }
    }

    /// <summary>Empfehlungsbox oben: aus den echten Limits aller Konten.</summary>
    void UpdateAdvice()
    {
        if (advLines == null || accs == null) return;
        var tips = Advisor.Build(accs.Where(a => a.LoggedIn).Select(a => (a.Model.Name, LimitsService.Read(a.Model.Id))), DateTime.Now);
        advLines.Children.Clear();
        if (accs.Count(a => a.LoggedIn) == 0) { advBox.Visibility = Visibility.Collapsed; return; }
        advBox.Visibility = Visibility.Visible;
        string Col(string k) => k switch { "go" => "#7FD39B", "push" => "#D97757", "warn" => "#E0A458", _ => "#8C8A82" };
        string Icon(string k) => k switch { "go" => "●", "push" => "▲", "warn" => "■", _ => "○" };
        advBox.BorderBrush = Palette.Ui(Col(tips[0].Kind));
        foreach (var t in tips)
        {
            var tb = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
            tb.Inlines.Add(new System.Windows.Documents.Run(Icon(t.Kind) + " ") { Foreground = Palette.Ui(Col(t.Kind)) });
            tb.Inlines.Add(new System.Windows.Documents.Run(t.Title + "  ") { Foreground = Palette.Ui(t.Kind == "info" ? "#C2C0B6" : Col(t.Kind)), FontWeight = FontWeights.SemiBold });
            tb.Inlines.Add(new System.Windows.Documents.Run(t.Text) { Foreground = Palette.Ui("#C2C0B6") });
            advLines.Children.Add(tb);
        }
    }

    void ApplyLimits(AccountVM v)
    {
        var li = LimitsService.Read(v.Model.Id);
        var f = li?.Five != null && li.Five.Valid ? li.Five : null;
        var w = li?.Seven != null && li.Seven.Valid ? li.Seven : null;
        bool exp5 = f == null && li?.Five != null, exp7 = w == null && li?.Seven != null; // Fenster abgelaufen = wieder frei
        v.HasLimits = f != null || w != null || exp5 || exp7;
        v.Has5 = f != null || exp5; v.L5 = f?.Pct ?? 0;
        v.Has7 = w != null || exp7; v.L7 = w?.Pct ?? 0;
        v.L5Info = f != null ? "Reset " + f.Resets.ToString("HH:mm") + " · " + Advisor.Short(f.Resets - DateTime.Now) : exp5 ? "zurückgesetzt" : "";
        v.L7Info = w != null ? "Reset " + w.Resets.ToString("ddd HH:mm", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " · " + Advisor.Short(w.Resets - DateTime.Now) : exp7 ? "zurückgesetzt" : "";
        if (v.HasLimits)
        {
            var sb = new System.Text.StringBuilder("Echte Plan-Limits (wie /usage), Stand " + li.At.ToString("HH:mm") + " Uhr.");
            if (f != null) sb.Append("\n5-Stunden-Limit: Reset " + f.Resets.ToString("HH:mm"));
            if (w != null) sb.Append("\nWochenlimit: Reset " + w.Resets.ToString("ddd HH:mm"));
            v.LimTip = sb.ToString();
        }
        else v.LimTip = "Noch kein Wert: Die echten Limit-Prozente erscheinen, sobald eine Sitzung dieses Kontos in der App läuft und geantwortet hat.";
        v.Changed();
        UpdateAdvice();
    }

    void UpdateUsageText(AccountVM v)
    {
        if (sums.TryGetValue(v.Model.Id, out var s) && s.All.Msgs > 0)
        {
            v.UsageText = $"heute {UsageService.Fmt(s.Today.Work)} · {Pricing.Short(s.Today.Cost)}\nWoche {UsageService.Fmt(s.Week.Work)} · {Pricing.Short(s.Week.Cost)}\ngesamt {UsageService.Fmt(s.All.Work)} · {Pricing.Short(s.All.Cost)}";
            v.CostTip = $"Geschätzter Gegenwert zu API-Listenpreisen:\nheute {Pricing.Money(s.Today.Cost)}\nWoche {Pricing.Money(s.Week.Cost)}\nMonat {Pricing.Money(s.Month.Cost)}\ngesamt {Pricing.Money(s.All.Cost)}";
            v.HasPct = s.BestWeek > 0; v.Pct = s.WeekPct;
            v.PctTip = $"Letzte 7 Tage: {UsageService.Fmt(s.Week.Work)} Tokens = {s.WeekPct:0} % deiner stärksten Woche ({UsageService.Fmt(s.BestWeek)}).\nDie echten Abo-Limits zeigt „Limits anzeigen (/usage)“ im Reiter Nutzung.";
        }
        else { v.UsageText = "noch keine Sitzungen"; v.HasPct = false; v.Pct = 0; v.PctTip = ""; }
        ApplyLimits(v);
    }

    async Task ScanAll()
    {
        if (scanning) return;
        scanning = true;
        try
        {
            var order = accs.OrderBy(v => v == CurVM ? 0 : 1).ToList();
            foreach (var vm in order)
            {
                var prog = new Progress<(int done, int total)>(p =>
                {
                    scanText = p.total == 0 ? "" : $"Lese Protokolle … {p.done}/{p.total} neue Dateien";
                    if (lblScan != null && vm == CurVM) lblScan.Text = scanText;
                });
                var data = await UsageService.Scan(vm.Model, prog);
                sums[vm.Model.Id] = UsageService.Summarize(data);
                scanned[vm.Model.Id] = data.Scanned;
                scanText = "";
                UpdateUsageText(vm);
                if (vm == CurVM) { RebuildProjects(keepSelection: true); if (tabUsage.IsChecked == true) BuildUsagePage(); }
            }
        }
        catch (Exception ex) { Status("Nutzung konnte nicht gelesen werden: " + ex.Message); }
        finally { scanning = false; scanText = ""; if (tabUsage.IsChecked == true) BuildUsagePage(); }
    }

    void OnAccountChanged()
    {
        var a = Cur;
        RebuildProjects();
        txtDir.Text = projs.FirstOrDefault(p => p.Exists)?.Path ?? "";
        txtAccInfo.Text = a == null ? "" : "Ordner: " + AccountService.ConfigDir(a);
        btnRemove.IsEnabled = a != null && !string.IsNullOrEmpty(a.Dir);
        btnEdit.IsEnabled = a != null;
        if (accs.Count == 1) Status("Tipp: Mit „+ Neues Konto“ legst du ein zweites Konto an.");
        UpdatePreview();
        if (tabUsage.IsChecked == true) BuildUsagePage();
    }

    void RebuildProjects(bool keepSelection = false)
    {
        var keep = keepSelection ? (lstProj.SelectedItem as ProjectVM)?.Path : null;
        projs.Clear();
        var a = Cur; if (a == null) return;
        var sum = CurSum;
        var info = sum?.Projects.ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase)
                   ?? new Dictionary<string, ProjectUsage>(StringComparer.OrdinalIgnoreCase);
        var last = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in info.Values) last[p.Path] = p.Last;
        for (int i = 0; i < a.Projects.Count; i++)
            if (!last.ContainsKey(a.Projects[i])) last[a.Projects[i]] = DateTime.Now.AddSeconds(-i);
        foreach (var p in a.Pinned) if (!last.ContainsKey(p)) last[p] = DateTime.MinValue;

        var filter = txtFilter.Text.Trim();
        var all = last.Keys
            .Where(p => !a.Hidden.Contains(p, StringComparer.OrdinalIgnoreCase) || a.Pinned.Contains(p))
            .Where(p => !p.StartsWith(Store.AppDir, StringComparison.OrdinalIgnoreCase) && !p.TrimEnd('\\').Equals(System.IO.Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            .Where(p => filter.Length == 0 || p.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(p => new { p, pin = a.Pinned.Contains(p), t = last[p], ex = Directory.Exists(p) })
            .OrderByDescending(x => x.pin).ThenByDescending(x => x.ex).ThenByDescending(x => x.t)
            .Take(80).ToList();
        long maxWork = info.Values.Count == 0 ? 0 : info.Values.Max(p => p.Work);
        foreach (var x in all)
        {
            var pv = new ProjectVM
            {
                Path = x.p, Pinned = x.pin, Exists = x.ex,
                Group = x.pin ? "Angeheftet" : x.ex ? "Zuletzt benutzt" : "Ordner nicht mehr vorhanden"
            };
            if (info.TryGetValue(x.p, out var u))
            {
                pv.Sessions = u.Sessions.ToString();
                pv.SessText = u.Sessions == 1 ? "1 Sitzung" : u.Sessions + " Sitzungen";
                pv.CostText = Pricing.Short(u.Cost);
                pv.Share = maxWork > 0 ? Math.Max(3, 100.0 * u.Work / maxWork) : 0;
                pv.Tokens = UsageService.Fmt(u.Work);
                pv.Ago = UsageService.Ago(u.Last);
            }
            else pv.Ago = "neu";
            projs.Add(pv);
        }
        txtEmptyProj.Visibility = projs.Count == 0 && txtFilter.Text.Trim().Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (keep != null) lstProj.SelectedItem = projs.FirstOrDefault(x => x.Path == keep);
    }

    void AddProject(Account a, string path)
    {
        a.Projects.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        a.Projects.Insert(0, path);
        a.Hidden.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        var unpinned = a.Projects.Where(p => !a.Pinned.Contains(p)).Skip(15).ToList();
        foreach (var u in unpinned) a.Projects.Remove(u);
    }

    string BuildArgs()
    {
        var a = new List<string>();
        switch (Sel(pnlSession)) { case "cont": a.Add("--continue"); break; case "res": a.Add("--resume"); break; }
        switch (Sel(pnlModel)) { case "opus": a.Add("--model opus"); break; case "sonnet": a.Add("--model sonnet"); break; case "haiku": a.Add("--model haiku"); break; }
        switch (Sel(pnlPerm))
        {
            case "edit": a.Add("--permission-mode acceptEdits"); break;
            case "plan": a.Add("--permission-mode plan"); break;
            case "bypass": a.Add("--dangerously-skip-permissions"); break;
        }
        var x = txtArgs.Text.Trim();
        if (x.Length > 0) a.Add(x);
        return string.Join(" ", a);
    }

    void UpdatePreview()
    {
        var a = Cur;
        var env = a != null && !string.IsNullOrEmpty(a.Dir) ? $"CLAUDE_CONFIG_DIR={a.Dir}  " : "";
        var il = txtPreview.Inlines; il.Clear();
        il.Add(new System.Windows.Documents.Run("› ") { Foreground = Palette.Ui("#D97757"), FontWeight = FontWeights.Bold });
        if (env.Length > 0) il.Add(new System.Windows.Documents.Run(env) { Foreground = Palette.Ui("#6F6D66") });
        il.Add(new System.Windows.Documents.Run("claude") { Foreground = Palette.Ui("#FAF9F5"), FontWeight = FontWeights.SemiBold });
        foreach (var tok in BuildArgs().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            il.Add(new System.Windows.Documents.Run(" " + tok) { Foreground = Palette.Ui(tok.StartsWith("-") ? "#E9A98F" : "#C2C0B6") });
    }

    string RequireClaude()
    {
        var p = AccountService.FindClaude(cfg.ClaudePath);
        if (p != null) return p;
        if (MsgBox.Ask(this, "Claude Code nicht gefunden",
                "Die Claude-Code-CLI (claude.exe) wurde nicht gefunden.\n\nInstalliere Claude Code oder wähle die Datei in den Einstellungen aus.",
                "Einstellungen öffnen", "Abbrechen"))
            Settings_Click(null, null);
        return AccountService.FindClaude(cfg.ClaudePath);
    }

    // ------------------------------------------------------------ Seiten
    void Tab_Click(object s, RoutedEventArgs e)
    {
        if (curSess != null) LeaveSession();
        bool usage = tabUsage.IsChecked == true;
        pageStart.Visibility = usage ? Visibility.Collapsed : Visibility.Visible;
        pageUsage.Visibility = usage ? Visibility.Visible : Visibility.Collapsed;
        if (usage) BuildUsagePage();
    }

    static TextBlock T(string text, double size = 13, string color = "#FAF9F5", bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = Palette.Ui(color),
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis
    };

    Border Card(UIElement c, double pad = 14) => new()
    {
        Background = Palette.Ui("#2D2C2A"), CornerRadius = new CornerRadius(6), Padding = new Thickness(pad), Child = c
    };

    void BuildUsagePage()
    {
        usageHost.Children.Clear();
        lblScan = null;
        var vm = CurVM; if (vm == null) return;
        var a = vm.Model; var s = CurSum;

        // Kopf
        var head = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hl = new StackPanel();
        hl.Children.Add(T(a.Name, 20, "#FAF9F5", true));
        hl.Children.Add(T(vm.LoggedIn ? (vm.Email ?? "angemeldet") : "nicht angemeldet", 12.5, vm.LoggedIn ? "#7FD39B" : "#E0A458"));
        head.Children.Add(hl);
        var hb = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var bScan = new Button { Content = "↻  Neu einlesen", Style = (Style)FindResource("Btn"), Padding = new Thickness(12, 6, 12, 6), FontSize = 12 };
        bScan.Click += (_, _) => { _ = ScanAll(); BuildUsagePage(); };
        var bLim = new Button { Content = "Limits anzeigen (/usage)", Style = (Style)FindResource("Btn"), Padding = new Thickness(12, 6, 12, 6), FontSize = 12, Margin = new Thickness(8, 0, 0, 0) };
        bLim.Click += (_, _) =>
        {
            RunClaude(a, AccountService.UserHome, "\"/usage\"", $"Nutzung · {a.Name}", "claude");
        };
        hb.Children.Add(bScan); hb.Children.Add(bLim);
        Grid.SetColumn(hb, 1); head.Children.Add(hb);
        usageHost.Children.Add(head);

        lblScan = T(scanText, 12, "#E5B84B"); lblScan.Margin = new Thickness(0, -8, 0, 8);
        usageHost.Children.Add(lblScan);

        if (s == null || s.All.Msgs == 0)
        {
            usageHost.Children.Add(Card(T(scanning ? "Protokolle werden gelesen …" : "Für dieses Konto gibt es noch keine Sitzungen. Starte Claude – danach erscheint hier die Nutzung.", 13, "#C2C0B6")));
            return;
        }

        // Kennzahlen
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 16) };
        void Stat(string title, Totals t)
        {
            var sp = new StackPanel();
            sp.Children.Add(T(title.ToUpperInvariant(), 11, "#8C8A82", true));
            sp.Children.Add(T(UsageService.Fmt(t.Work), 26, "#D97757", true));
            sp.Children.Add(T("Tokens", 11.5, "#8C8A82"));
            sp.Children.Add(T($"{t.Msgs:N0} Nachrichten", 12, "#C2C0B6"));
            sp.Children.Add(T($"{t.Sessions} Sitzungen", 12, "#C2C0B6"));
            sp.Children.Add(T(Pricing.Dollar(t.Cost), 12.5, "#E5B84B", true));
            sp.Children.Add(T(Pricing.Euro(t.Cost), 12, "#B8963F"));
            var c = Card(sp); c.Margin = new Thickness(0, 0, 10, 0);
            c.ToolTip = $"Eingabe {t.In:N0}\nAusgabe {t.Out:N0}\nCache schreiben {t.CacheWrite:N0}\nCache lesen {t.CacheRead:N0}";
            grid.Children.Add(c);
        }
        Stat("Heute", s.Today); Stat("7 Tage", s.Week); Stat("30 Tage", s.Month); Stat("Gesamt", s.All);
        usageHost.Children.Add(grid);

        // Balken: letzte 14 Tage
        var chartBox = new StackPanel();
        chartBox.Children.Add(T("LETZTE 14 TAGE  (Tokens pro Tag)", 11, "#8C8A82", true));
        var bars = new UniformGrid { Columns = 14, Height = 130, Margin = new Thickness(0, 10, 0, 0) };
        long max = Math.Max(1, s.Days.Max(d => d.work));
        foreach (var (day, work) in s.Days)
        {
            var cell = new Grid { Margin = new Thickness(3, 0, 3, 0) };
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            double h = work == 0 ? 2 : Math.Max(4, 96.0 * work / max);
            var bar = new Border
            {
                Height = h, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(3),
                Background = Palette.Brush(day == DateTime.Today ? "#E98F6C" : (work == 0 ? "#3E3C39" : "#D97757")),
                ToolTip = $"{day:dddd, dd.MM.yyyy}\n{work:N0} Tokens"
            };
            cell.Children.Add(bar);
            var lab = T(day.ToString("dd", CultureInfo.InvariantCulture), 10.5, day == DateTime.Today ? "#FAF9F5" : "#8C8A82");
            lab.HorizontalAlignment = HorizontalAlignment.Center; lab.Margin = new Thickness(0, 6, 0, 0);
            Grid.SetRow(lab, 1); cell.Children.Add(lab);
            bars.Children.Add(cell);
        }
        chartBox.Children.Add(bars);
        var chart = Card(chartBox); chart.Margin = new Thickness(0, 0, 0, 16);
        usageHost.Children.Add(chart);

        // Modelle + Projekte
        var two = new UniformGrid { Columns = 2 };
        var mp = new StackPanel();
        mp.Children.Add(T("MODELLE  (Nachrichten)", 11, "#8C8A82", true));
        long mtot = Math.Max(1, s.Models.Sum(m => m.msgs));
        foreach (var (model, n) in s.Models.Take(6))
        {
            var row = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = T(model.Replace("claude-", ""), 12.5); row.Children.Add(name);
            var cnt = T($"{n:N0}  ·  {100.0 * n / mtot:0}%", 12, "#C2C0B6"); Grid.SetColumn(cnt, 1); row.Children.Add(cnt);
            mp.Children.Add(row);
            mp.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = Palette.Ui("#D97757"),
                HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, 230.0 * n / mtot), Margin = new Thickness(0, 4, 0, 0) });
        }
        var left = Card(mp); left.Margin = new Thickness(0, 0, 10, 0);
        two.Children.Add(left);

        var pp = new StackPanel();
        pp.Children.Add(T("TOP-PROJEKTE  (Tokens gesamt)", 11, "#8C8A82", true));
        foreach (var p in s.Projects.OrderByDescending(p => p.Work).Take(7))
        {
            var row = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var leaf = Path.GetFileName(p.Path.TrimEnd('\\', '/')); if (string.IsNullOrEmpty(leaf)) leaf = p.Path;
            var nm = T(leaf, 12.5); nm.ToolTip = p.Path; row.Children.Add(nm);
            var v = T($"{UsageService.Fmt(p.Work)}  ·  {p.Sessions} S.", 12, "#C2C0B6"); v.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(v, 1); row.Children.Add(v);
            pp.Children.Add(row);
        }
        two.Children.Add(Card(pp));
        usageHost.Children.Add(two);

        var when = scanned.TryGetValue(a.Id, out var d) ? d.ToString("dd.MM.yyyy HH:mm") : "–";
        var foot = T($"Quelle: lokale Sitzungsprotokolle in {Path.Combine(AccountService.ConfigDir(a), "projects")}  ·  Stand {when}\n" +
                     $"Tokens = Eingabe + Ausgabe + Cache-Schreiben. Cache-Lesen (gesamt {UsageService.Fmt(s.All.CacheRead)}) ist nicht mitgezählt. Geldbeträge sind eine Schätzung zu API-Listenpreisen (Kurs 1 $ = {Pricing.EurPerUsd:0.00} €) – bei einem Abo zahlst du stattdessen den Festpreis. " +
                     "Die echten Abo-Limits (5-Stunden/Woche) kennt nur Claude selbst – dafür der Button oben.", 11, "#8C8A82");
        foot.TextWrapping = TextWrapping.Wrap; foot.Margin = new Thickness(2, 14, 0, 0);
        usageHost.Children.Add(foot);
    }

    // ------------------------------------------------------------ Ereignisse
    void Acc_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (suppress || Cur == null) return;
        cfg.Last = Cur.Id;
        txtFilter.Text = "";
        OnAccountChanged();
    }

    void Proj_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (lstProj.SelectedItem is ProjectVM p) txtDir.Text = p.Path;
    }

    void Filter_Changed(object s, TextChangedEventArgs e) { if (IsLoaded) RebuildProjects(); }

    void Proj_DoubleClick(object s, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && FindParent<Button>(d) != null) return;
        if (lstProj.SelectedItem != null) Start_Click(null, null);
    }

    static T FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null) { if (d is T t) return t; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d); }
        return null;
    }

    void Pin_Click(object s, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button b && b.DataContext is ProjectVM pv && Cur is Account a)
        {
            if (a.Pinned.Contains(pv.Path)) a.Pinned.Remove(pv.Path); else a.Pinned.Add(pv.Path);
            var keep = pv.Path;
            RebuildProjects();
            lstProj.SelectedItem = projs.FirstOrDefault(x => x.Path == keep);
            Store.Save(cfg);
            e.Handled = true;
        }
    }

    void RemoveProject_Click(object s, RoutedEventArgs e)
    {
        if (lstProj.SelectedItem is ProjectVM pv && Cur is Account a)
        {
            a.Projects.Remove(pv.Path); a.Pinned.Remove(pv.Path);
            if (!a.Hidden.Contains(pv.Path)) a.Hidden.Add(pv.Path);
            RebuildProjects(); Store.Save(cfg);
            Status("Aus der Liste entfernt (die Sitzungsdaten bleiben unangetastet).");
        }
    }

    void Browse_Click(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Projektordner für Claude wählen" };
        var cur = txtDir.Text.Trim().Trim('"');
        if (Directory.Exists(cur)) dlg.InitialDirectory = cur;
        if (dlg.ShowDialog(this) == true) txtDir.Text = dlg.FolderName;
    }

    void Window_Drop(object s, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Length > 0)
        {
            var p = f[0];
            if (File.Exists(p)) p = Path.GetDirectoryName(p);
            if (Directory.Exists(p)) { txtDir.Text = p; Status("Ordner übernommen: " + p); }
        }
    }

    void Dir_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Start_Click(null, null); }
    void Opt_Click(object s, RoutedEventArgs e) => UpdatePreview();
    void Args_Changed(object s, TextChangedEventArgs e) { if (IsLoaded) UpdatePreview(); }

    void Start_Click(object s, RoutedEventArgs e)
    {
        var a = Cur; if (a == null) return;
        var dir = txtDir.Text.Trim().Trim('"');
        if (dir.Length == 0 || !Directory.Exists(dir))
        {
            MsgBox.Info(this, "Ordner fehlt", "Bitte zuerst einen vorhandenen Projektordner wählen.");
            return;
        }
        if (Sel(pnlPerm) == "bypass" &&
            !MsgBox.Ask(this, "Achtung", "Alle Rückfragen sind abgeschaltet: Claude darf ohne Nachfrage Dateien ändern und Befehle ausführen.\n\nWirklich so starten?", "Ja, starten", "Abbrechen"))
            return;
        var exe = RequireClaude(); if (exe == null) return;

        // Nicht angemeldet? Dann zuerst anmelden, sonst fragt Claude im Terminal nach dem Login.
        var (isIn, _) = AccountService.ReadStatus(a);
        if (!isIn)
        {
            if (MsgBox.Ask(this, "Noch nicht angemeldet",
                    $"„{a.Name}“ ist in Claude Code noch nicht angemeldet. Ohne Anmeldung würde Claude beim Start nach dem Login fragen.\n\n" +
                    "Jetzt anmelden? Danach kannst du auf „Claude starten“ klicken.", "Jetzt anmelden", "Trotzdem starten"))
            {
                Login_Click(null, null);
                return;
            }
        }

        dir = Path.GetFullPath(dir);
        txtDir.Text = dir;
        AddProject(a, dir);
        SaveAll();
        var leaf = Path.GetFileName(dir.TrimEnd('\\')); if (leaf.Length == 0) leaf = dir;
        try
        {
            RunClaude(a, dir, BuildArgs(), $"{a.Name} · {leaf}", "claude");
            Status($"Gestartet: {a.Name} in {dir}");
        }
        catch (Exception ex) { MsgBox.Info(this, "Start fehlgeschlagen", ex.Message); }
        RebuildProjects();
        lstProj.SelectedItem = projs.FirstOrDefault(x => string.Equals(x.Path, dir, StringComparison.OrdinalIgnoreCase));
    }

    void Login_Click(object s, RoutedEventArgs e)
    {
        var a = Cur; if (a == null) return;
        var exe = RequireClaude(); if (exe == null) return;
        bool priv = chkPrivate.IsChecked == true;
        RunClaude(a, AccountService.UserHome, "auth login", $"Anmelden · {a.Name}", "login", priv);
        Status(priv ? $"Anmeldung „{a.Name}“: Es öffnet sich ein PRIVATES Browserfenster – dort mit dem gewünschten Konto anmelden."
                    : $"Anmeldung „{a.Name}“ läuft im Terminalfenster (öffnet den Browser).");
    }

    void Logout_Click(object s, RoutedEventArgs e)
    {
        var a = Cur; if (a == null) return;
        if (!MsgBox.Ask(this, "Abmelden", $"„{a.Name}“ abmelden?", "Abmelden", "Abbrechen")) return;
        var exe = RequireClaude(); if (exe == null) return;
        RunClaude(a, AccountService.UserHome, "auth logout", $"Abmelden · {a.Name}", "logout");
        Status($"Abmeldung für „{a.Name}“ gestartet.");
    }

    void OpenCfg_Click(object s, RoutedEventArgs e)
    {
        var a = Cur; if (a == null) return;
        var d = AccountService.ConfigDir(a);
        Directory.CreateDirectory(d);
        Process.Start("explorer.exe", $"\"{d}\"");
    }

    void NewAccount_Click(object s, RoutedEventArgs e)
    {
        var dlg = new AccountDialog(this, null);
        if (dlg.ShowDialog() != true) return;
        var slug = AccountService.Slug(dlg.AccName);
        var dir = Path.Combine(AccountService.UserHome, ".claude-" + slug); int i = 2;
        while (Directory.Exists(dir) || cfg.Accounts.Any(x => string.Equals(x.Dir, dir, StringComparison.OrdinalIgnoreCase)))
            dir = Path.Combine(AccountService.UserHome, $".claude-{slug}-{i++}");
        var a = new Account { Name = dlg.AccName, Dir = dir, Color = dlg.AccColor };
        if (!string.IsNullOrEmpty(dlg.NewImage)) { try { a.Image = Avatars.Adopt(a.Id, dlg.NewImage); } catch { } }
        AccountService.InitDir(dir, dlg.Share);
        cfg.Accounts.Add(a);
        var vm = new AccountVM(a); accs.Add(vm);
        UpdateUsageText(vm);
        lstAcc.SelectedItem = vm;
        Store.Save(cfg); RefreshStatus();
        Status($"„{a.Name}“ angelegt. Jetzt „Anmelden“ klicken (mit Haken „privat“).");
    }

    void EditAccount_Click(object s, RoutedEventArgs e)
    {
        var vm = lstAcc.SelectedItem as AccountVM; if (vm == null) return;
        var dlg = new AccountDialog(this, vm.Model);
        if (dlg.ShowDialog() != true) return;
        vm.Model.Name = dlg.AccName; vm.Model.Color = dlg.AccColor;
        if (dlg.NewImage != null)
        {
            var oldImg = vm.Model.Image;
            if (dlg.NewImage.Length == 0) vm.Model.Image = "";
            else { try { vm.Model.Image = Avatars.Adopt(vm.Model.Id, dlg.NewImage); } catch { MsgBox.Info(this, "Bild nicht geladen", "Die Datei konnte nicht als Bild gelesen werden."); } }
            if (vm.Model.Image != oldImg) Avatars.Delete(oldImg);
        }
        vm.Changed(); Store.Save(cfg);
        if (tabUsage.IsChecked == true) BuildUsagePage();
    }

    void RemoveAccount_Click(object s, RoutedEventArgs e)
    {
        var vm = lstAcc.SelectedItem as AccountVM;
        if (vm == null || string.IsNullOrEmpty(vm.Model.Dir)) return;
        if (!MsgBox.Ask(this, "Konto entfernen",
                $"„{vm.Name}“ aus der Liste entfernen?\n\nDer Ordner mit Anmeldung und Verlauf bleibt erhalten:\n{vm.Model.Dir}", "Entfernen", "Abbrechen"))
            return;
        cfg.Accounts.Remove(vm.Model);
        accs.Remove(vm);
        lstAcc.SelectedItem = accs.FirstOrDefault();
        Store.Save(cfg);
    }

    void Settings_Click(object s, RoutedEventArgs e)
    {
        new SettingsWindow(this, cfg).ShowDialog();
        Store.Save(cfg);
        ApplyCfg();
    }

    void Site_Click(object s, MouseButtonEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://kotsch.tech") { UseShellExecute = true });
}
