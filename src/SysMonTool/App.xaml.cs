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

        // Центр агрегации: SysMonTool.exe --center
        if (e.Args.Contains("--center"))
        {
            var centerDir = AppContext.BaseDirectory;
            var centerRules = RulesStore.Load(centerDir);
            var centerSettingsStore = SettingsStore.Load(centerDir);
            _engine = new MonitorEngine(centerRules, centerSettingsStore.Settings, new HistoryStore(centerDir));

            _server = new LocalServer(_engine, Path.Combine(centerDir, "web"), centerSettingsStore, center: true);
            _server.Start();

            MainWindow = new MainWindow(_engine, _server);
            MainWindow.Title = "Системный монитор — центр агрегации";
            MainWindow.Show();
            return;
        }

        var baseDir = AppContext.BaseDirectory;
        var rules = RulesStore.Load(baseDir);
        var settingsStore = SettingsStore.Load(baseDir);
        _engine = new MonitorEngine(rules, settingsStore.Settings, new HistoryStore(baseDir));
        _engine.Start();

        _server = new LocalServer(_engine, Path.Combine(baseDir, "web"), settingsStore);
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
