using System.IO;
using System.Windows;
using SysMonTool.Core;
using SysMonTool.Server;

namespace SysMonTool;

public partial class App : Application
{
    private MonitorEngine? _engine;
    private LocalServer? _server;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var baseDir = AppContext.BaseDirectory;
        var rules = RulesStore.Load(baseDir);

        _engine = new MonitorEngine(rules);
        _engine.Start();

        _server = new LocalServer(_engine, Path.Combine(baseDir, "web"));
        _server.Start();

        MainWindow = new MainWindow(_engine, _server);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _engine?.Stop();
        _server?.Stop();
        base.OnExit(e);
    }
}
