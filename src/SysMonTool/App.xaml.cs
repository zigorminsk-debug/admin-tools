using System.IO;
using System.Windows;
using System.Windows.Threading;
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

        // Глобальная защита: приложение не должно закрываться молча.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        try
        {
            Run(e.Args);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Ошибка при запуске приложения", ex);
            ShowCrashMessage("Приложение не смогло запуститься.\n\n" + ex.Message +
                             "\n\nПодробности в файле data/crash.log", ex);
        }
    }

    private void Run(string[] args)
    {
        // Центр агрегации: SysMonTool.exe --center
        if (args.Contains("--center"))
        {
            var centerDir = AppContext.BaseDirectory;
            var centerRules = RulesStore.Load(centerDir);
            var centerSettingsStore = SettingsStore.Load(centerDir);
            _engine = new MonitorEngine(centerRules, centerSettingsStore, new HistoryStore(centerDir));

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
        _engine = new MonitorEngine(rules, settingsStore, new HistoryStore(baseDir));
        _engine.Start();

        _server = new LocalServer(_engine, Path.Combine(baseDir, "web"), settingsStore);
        _server.Start();

        MainWindow = new MainWindow(_engine, _server);
        MainWindow.Show();
    }

    // Исключения на UI-потоке: логируем, показываем и не даём приложению умереть
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        CrashLog.Write("Необработанное исключение на UI-потоке", e.Exception);
        ShowCrashMessage("В приложении произошла ошибка.\n\n" + e.Exception.Message +
                         "\n\nПодробности в файле data/crash.log", e.Exception);
        e.Handled = true; // приложение продолжает работать
    }

    // Исключения на фоновых потоках: логируем и показываем причину
    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        CrashLog.Write("Необработанное исключение на фоновом потоке", ex);
        ShowCrashMessage("В приложении произошла ошибка (фоновый поток).\n\n" +
                         (ex?.Message ?? e.ExceptionObject?.ToString() ?? "неизвестно") +
                         "\n\nПодробности в файле data/crash.log", ex);
    }

    private void ShowCrashMessage(string text, Exception? ex)
    {
        try
        {
            MessageBox.Show(text, "Системный монитор — ошибка",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch
        {
            // Если не удалось показать окно — хоть запишем в лог (уже записано выше)
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _engine?.Stop();
        _server?.Stop();
        base.OnExit(e);
    }
}
