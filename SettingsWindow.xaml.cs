using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace ClaudeCodeGraphicalCLI;

public partial class SettingsWindow : Window
{
    readonly AppConfig cfg;

    public SettingsWindow(Window owner, AppConfig c)
    {
        InitializeComponent();
        Dwm.Dark(this);
        Owner = owner; cfg = c;
        Pick(this, "th", cfg.Theme);
        Pick(this, "cd", cfg.Compact ? "compact" : "full");
        chkUsage.IsChecked = cfg.StartOnUsage;
        (cfg.Mode == "embed" ? rbEmbed : cfg.Terminal == "ps" ? rbPs : rbWt).IsChecked = true;
        Pick(this, "fs", cfg.TermFont.ToString());
        chkProbe.IsChecked = cfg.ProbeOn;
        Pick(this, "pm", cfg.ProbeMinutes.ToString());
        pnlProbe.IsEnabled = cfg.ProbeOn;
        txtRate.Text = cfg.EurRate.ToString("0.00##", CultureInfo.GetCultureInfo("de-DE"));
        ShowExe();
    }

    /// <summary>Wählt in einer Chip-Gruppe den Eintrag mit passendem Tag.</summary>
    static void Pick(DependencyObject root, string group, string tag)
    {
        foreach (var rb in All<RadioButton>(root))
            if (rb.GroupName == group && (string)rb.Tag == tag) { rb.IsChecked = true; return; }
    }

    static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject
    {
        foreach (var ch in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
        {
            if (ch is T t) yield return t;
            foreach (var d in All<T>(ch)) yield return d;
        }
    }

    void ShowExe()
    {
        var p = AccountService.FindClaude(cfg.ClaudePath);
        txtExe.Text = p ?? "";
        tExeState.Text = p != null ? "✓ gefunden" : "✗ nicht gefunden, bitte claude.exe auswählen";
        tExeState.Foreground = Palette.Ui(p != null ? "#7FD39B" : "#E0A458");
    }

    void BrowseExe_Click(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "claude.exe wählen", Filter = "Claude (claude.exe;claude.cmd)|claude.exe;claude.cmd|Alle Dateien|*.*" };
        if (dlg.ShowDialog(this) == true) { cfg.ClaudePath = dlg.FileName; ShowExe(); }
    }

    void Theme_Click(object s, RoutedEventArgs e)
    {
        cfg.Theme = (string)((RadioButton)s).Tag;
        Theme.Apply(cfg.Theme);          // wirkt sofort in allen Fenstern
        Dwm.Refresh(this);
    }

    void Term_Click(object s, RoutedEventArgs e)
    {
        cfg.Mode = rbEmbed.IsChecked == true ? "embed" : "ext";
        if (rbEmbed.IsChecked != true) cfg.Terminal = rbPs.IsChecked == true ? "ps" : "wt";
    }

    void Density_Click(object s, RoutedEventArgs e) => cfg.Compact = (string)((RadioButton)s).Tag == "compact";

    void Font_Click(object s, RoutedEventArgs e) => cfg.TermFont = int.Parse((string)((RadioButton)s).Tag);

    void Opt_Click(object s, RoutedEventArgs e)
    {
        cfg.StartOnUsage = chkUsage.IsChecked == true;
        cfg.ProbeOn = chkProbe.IsChecked == true;
        pnlProbe.IsEnabled = cfg.ProbeOn;
    }

    void Probe_Click(object s, RoutedEventArgs e) => cfg.ProbeMinutes = int.Parse((string)((RadioButton)s).Tag);

    void Rate_Changed(object s, RoutedEventArgs e)
    {
        var t = txtRate.Text.Trim().Replace(',', '.');
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is > 0.1 and < 10) cfg.EurRate = v;
        txtRate.Text = cfg.EurRate.ToString("0.00##", CultureInfo.GetCultureInfo("de-DE"));
    }

    void OpenData_Click(object s, RoutedEventArgs e)
    {
        System.IO.Directory.CreateDirectory(Store.AppDir);
        Process.Start("explorer.exe", $"\"{Store.AppDir}\"");
    }

    void Site_Click(object s, MouseButtonEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://kotsch.tech") { UseShellExecute = true });

    void Done_Click(object s, RoutedEventArgs e) { Rate_Changed(null, null); Close(); }
}
