using System.Diagnostics;
using System.Windows;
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
        (cfg.Mode == "embed" ? rbEmbed : cfg.Terminal == "ps" ? rbPs : rbWt).IsChecked = true;
        ShowExe();
    }

    void ShowExe()
    {
        var p = AccountService.FindClaude(cfg.ClaudePath);
        txtExe.Text = p ?? "";
        tExeState.Text = p != null ? "✓ gefunden" : "✗ nicht gefunden – bitte claude.exe auswählen";
        tExeState.Foreground = Palette.Brush(p != null ? "#7FD39B" : "#E0A458");
    }

    void BrowseExe_Click(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "claude.exe wählen", Filter = "Claude (claude.exe;claude.cmd)|claude.exe;claude.cmd|Alle Dateien|*.*" };
        if (dlg.ShowDialog(this) == true) { cfg.ClaudePath = dlg.FileName; ShowExe(); }
    }

    void Term_Click(object s, RoutedEventArgs e)
    {
        cfg.Mode = rbEmbed.IsChecked == true ? "embed" : "ext";
        if (rbEmbed.IsChecked != true) cfg.Terminal = rbPs.IsChecked == true ? "ps" : "wt";
    }

    void OpenData_Click(object s, RoutedEventArgs e)
    {
        System.IO.Directory.CreateDirectory(Store.AppDir);
        Process.Start("explorer.exe", $"\"{Store.AppDir}\"");
    }

    void Site_Click(object s, MouseButtonEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://kotsch.tech") { UseShellExecute = true });

    void Done_Click(object s, RoutedEventArgs e) => Close();
}
