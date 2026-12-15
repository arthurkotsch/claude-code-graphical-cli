using System.Windows;

namespace ClaudeCodeGraphicalCLI;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Theme.Apply(Store.Load().Theme);
        base.OnStartup(e);
    }
}