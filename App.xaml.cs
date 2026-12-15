using System.Runtime.InteropServices;
using System.Windows;

namespace ClaudeCodeGraphicalCLI;

public partial class App : Application
{
    [DllImport("shell32.dll", SetLastError = true)]
    static extern void SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);

    protected override void OnStartup(StartupEventArgs e)
    {
        // Eigene Programm-ID: Die Taskleiste fasst die App nicht mehr mit älteren Einträgen (und deren zwischengespeichertem Symbol) zusammen.
        try { SetCurrentProcessExplicitAppUserModelID("KotschTech.ClaudeCodeGraphicalCLI"); } catch { }
        Theme.Apply(Store.Load().Theme);
        base.OnStartup(e);
    }
}
