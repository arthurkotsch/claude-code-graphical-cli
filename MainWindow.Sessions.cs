using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Eingebettete Terminal-Sitzungen (Tabs) im Hauptfenster.</summary>
public class SessionTab
{
    public Account Acc;
    public string Title, Kind, WorkDir, Args, Leaf;
    public bool Priv, Ended;
    public TerminalView View;
    public Border Chip; public Ellipse Dot; public TextBlock Label; public Button Close;
}

public partial class MainWindow
{
    readonly List<SessionTab> sessions = new();
    SessionTab curSess;
    bool cmdsBuilt;

    static readonly (string cmd, string desc)[] SlashCommands =
    {
        ("/clear", "Neuer Kontext – Verlauf leeren"),
        ("/compact", "Verlauf zusammenfassen (spart Platz)"),
        ("/resume", "Frühere Sitzung auswählen"),
        ("/usage", "Limits und Nutzung anzeigen"),
        ("/status", "Status, Konto und Modell"),
        ("/model", "Modell auswählen"),
        ("/memory", "CLAUDE.md bearbeiten"),
        ("/init", "CLAUDE.md für das Projekt anlegen"),
        ("/mcp", "MCP-Server verwalten"),
        ("/permissions", "Berechtigungen ansehen"),
        ("/help", "Hilfe"),
        ("/exit", "Sitzung beenden"),
    };

    /// <summary>Startet Claude entweder eingebettet (Standard) oder im externen Terminal.</summary>
    void RunClaude(Account a, string workDir, string args, string title, string kind, bool priv = false)
    {
        var exe = RequireClaude(); if (exe == null) return;
        if (cfg.Mode != "embed")
        {
            Launcher.Run(cfg, a, exe, workDir, args, title, priv);
            return;
        }
        _ = OpenSession(a, exe, workDir, args, title, kind, priv);
    }

    async Task OpenSession(Account a, string exe, string workDir, string args, string title, string kind, bool priv)
    {
        var t = new SessionTab { Acc = a, Title = title, Kind = kind, WorkDir = workDir, Args = args, Priv = priv };
        t.Leaf = System.IO.Path.GetFileName(workDir.TrimEnd('\\', '/')); if (string.IsNullOrEmpty(t.Leaf)) t.Leaf = workDir;
        t.View = new TerminalView { Visibility = Visibility.Collapsed };
        t.View.ProcessExited += code => OnSessionExited(t, code);
        t.View.FilesDropped += list => InsertPaths(t, list);
        termHost.Children.Add(t.View);
        t.Chip = BuildChip(t);
        pnlTabs.Children.Add(t.Chip);
        sessions.Add(t);
        SelectSession(t);
        try
        {
            await t.View.StartAsync(Launcher.BuildCommandLine(exe, args), workDir, Launcher.BuildEnv(a, priv));
            if (cfg.TermFont != 14) t.View.SetFontSize(cfg.TermFont);
        }
        catch (Exception ex)
        {
            tbSessState.Text = "Fehler";
            MsgBox.Info(this, "Terminal konnte nicht gestartet werden",
                "Das eingebettete Terminal braucht die Microsoft-WebView2-Laufzeit (bei Windows 11 dabei).\n\n" + ex.Message +
                "\n\nIn den Einstellungen kannst du auf ein externes Terminal umstellen.");
        }
    }

    Border BuildChip(SessionTab t)
    {
        t.Dot = new Ellipse { Width = 8, Height = 8, Fill = Palette.Ui("#7FD39B"), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        t.Label = T(t.Title, 13, "#D8D6CC"); t.Label.MaxWidth = 200; t.Label.TextTrimming = TextTrimming.CharacterEllipsis;
        t.Close = new Button { Content = "✕", Style = (Style)FindResource("IconBtn"), Width = 24, Height = 24, FontSize = 12, Margin = new Thickness(8, 0, -3, 0), ToolTip = "Sitzung schließen" };
        t.Close.Click += (_, _) => CloseSession(t);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(t.Dot); sp.Children.Add(t.Label); sp.Children.Add(t.Close);
        // Linker Streifen in der Kontofarbe: zeigt auf einen Blick, zu welchem Konto die Sitzung gehört.
        var b = new Border
        {
            Background = Palette.Ui("#2D2C2A"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 6, 8, 6),
            BorderThickness = new Thickness(4, 0, 0, 0), BorderBrush = Palette.Brush(t.Acc.Color),
            Margin = new Thickness(0, 0, 8, 7), Cursor = Cursors.Hand, Child = sp, ToolTip = $"{t.Acc.Name} · {t.WorkDir}"
        };
        b.MouseLeftButtonUp += (_, _) => SelectSession(t);
        b.MouseEnter += (_, _) => { if (t != curSess) b.Background = Palette.Ui("#3A3836"); };
        b.MouseLeave += (_, _) => StyleChips();
        return b;
    }

    void StyleChips()
    {
        foreach (var s in sessions)
        {
            bool sel = s == curSess;
            s.Chip.Background = Palette.Ui(sel ? "#D97757" : "#2D2C2A");
            s.Label.Foreground = Palette.Ui(sel ? "#FFFFFF" : "#D8D6CC");
            s.Label.FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
            s.Close.Foreground = Palette.Ui(sel ? "#FFFFFF" : "#8C8A82");
        }
    }

    void ApplyLayout(bool sessionMode)
    {
        hdr.Visibility = accPanel.Visibility = ftr.Visibility = sessionMode ? Visibility.Collapsed : Visibility.Visible;
        colAcc.Width = new GridLength(sessionMode ? 0 : 310);
        colGap.Width = new GridLength(sessionMode ? 0 : 20);
        root.Margin = sessionMode ? new Thickness(16, 14, 16, 16) : new Thickness(28, 22, 28, 24);
    }

    void SelectSession(SessionTab t)
    {
        curSess = t;
        tabStart.IsChecked = false; tabUsage.IsChecked = false;
        pageStart.Visibility = Visibility.Collapsed; pageUsage.Visibility = Visibility.Collapsed;
        pageSession.Visibility = Visibility.Visible;
        ApplyLayout(true);
        foreach (var s in sessions) s.View.Visibility = s == t ? Visibility.Visible : Visibility.Collapsed;
        tbSessInfo.Text = $"{t.Acc.Name} · {t.Leaf}";
        UpdateSessionState(t);
        StyleChips();
        t.View.Refit();
        t.View.FocusTerminal();
    }

    void LeaveSession()
    {
        curSess = null;
        pageSession.Visibility = Visibility.Collapsed;
        ApplyLayout(false);
        StyleChips();
    }

    void UpdateSessionState(SessionTab t)
    {
        if (t != curSess) return;
        tbSessState.Text = t.Ended ? "● beendet" : "● läuft";
        tbSessState.Foreground = Palette.Ui(t.Ended ? "#8C8A82" : "#7FD39B");
        btnRestart.Visibility = t.Ended && t.Kind == "claude" ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnSessionExited(SessionTab t, int code)
    {
        t.Ended = true;
        t.Dot.Fill = Palette.Ui("#8C8A82");
        UpdateSessionState(t);
        RefreshStatus();
        if (t.Kind == "login" && code == 0)
        {
            Status($"✓ Anmeldung für „{t.Acc.Name}“ abgeschlossen.");
            _ = Task.Delay(1200).ContinueWith(_ => Dispatcher.Invoke(() => { CloseSession(t, force: true); }));
        }
        else if (t.Kind == "logout" && code == 0)
        {
            Status($"„{t.Acc.Name}“ abgemeldet.");
            _ = Task.Delay(1200).ContinueWith(_ => Dispatcher.Invoke(() => { CloseSession(t, force: true); }));
        }
    }

    void CloseSession(SessionTab t, bool force = false)
    {
        if (!sessions.Contains(t)) return;
        if (!force && t.View.Running &&
            !MsgBox.Ask(this, "Sitzung beenden", $"„{t.Title}“ läuft noch. Wirklich beenden?", "Beenden", "Abbrechen"))
            return;
        sessions.Remove(t);
        pnlTabs.Children.Remove(t.Chip);
        termHost.Children.Remove(t.View);
        t.View.Close();
        if (curSess == t)
        {
            var next = sessions.LastOrDefault();
            if (next != null) SelectSession(next);
            else { LeaveSession(); tabStart.IsChecked = true; Tab_Click(null, null); }
        }
    }

    void Restart_Click(object s, RoutedEventArgs e)
    {
        var t = curSess; if (t == null) return;
        var exe = RequireClaude(); if (exe == null) return;
        CloseSession(t, force: true);
        _ = OpenSession(t.Acc, exe, t.WorkDir, t.Args, t.Title, t.Kind, t.Priv);
    }

    void InsertPaths(SessionTab t, string list)
    {
        var parts = list.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Contains(' ') ? $"\"{p}\"" : p);
        t.View.Send(string.Join(" ", parts) + " ");
    }

    // ---- Werkzeugleiste
    void Model_Click(object s, RoutedEventArgs e)
    {
        if (curSess == null || s is not Button b) return;
        curSess.View.SendCommand("/model " + b.Tag);
        curSess.View.FocusTerminal();
    }
    void Mode_Click(object s, RoutedEventArgs e) { curSess?.View.Send("\u001b[Z"); curSess?.View.FocusTerminal(); }
    void Stop_Click(object s, RoutedEventArgs e) { curSess?.View.Send("\u001b"); curSess?.View.FocusTerminal(); }
    void FontPlus_Click(object s, RoutedEventArgs e) => curSess?.View.SetFont(+1);
    void FontMinus_Click(object s, RoutedEventArgs e) => curSess?.View.SetFont(-1);

    void Attach_Click(object s, RoutedEventArgs e)
    {
        if (curSess == null) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Datei für Claude auswählen", Multiselect = true, InitialDirectory = Directory.Exists(curSess.WorkDir) ? curSess.WorkDir : null };
        if (dlg.ShowDialog(this) == true) InsertPaths(curSess, string.Join("\n", dlg.FileNames));
        curSess.View.FocusTerminal();
    }

    void Cmds_Click(object s, RoutedEventArgs e)
    {
        if (!cmdsBuilt)
        {
            cmdsBuilt = true;
            foreach (var (cmd, desc) in SlashCommands)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.Children.Add(T(cmd, 12.5, "#D97757", true));
                var d = T(desc, 12, "#C2C0B6"); Grid.SetColumn(d, 1); g.Children.Add(d);
                var b = new Button
                {
                    Style = (Style)FindResource("Btn"), Background = Brushes.Transparent, Content = g,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7), Tag = cmd
                };
                b.Click += (_, _) => { popCmds.IsOpen = false; curSess?.View.SendCommand(cmd); curSess?.View.FocusTerminal(); };
                pnlCmds.Children.Add(b);
            }
        }
        popCmds.IsOpen = true;
    }

    /// <summary>Beim Schließen: laufende Sitzungen beenden.</summary>
    bool ConfirmCloseSessions()
    {
        int running = sessions.Count(x => x.View.Running);
        if (running > 0 && !MsgBox.Ask(this, "Programm beenden", $"{running} Sitzung(en) laufen noch und werden beendet. Fortfahren?", "Beenden", "Abbrechen"))
            return false;
        foreach (var x in sessions.ToList()) x.View.Close();
        return true;
    }
}
