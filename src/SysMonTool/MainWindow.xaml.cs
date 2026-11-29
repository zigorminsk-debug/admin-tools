using System.Diagnostics;
using System.Windows;
using SysMonTool.Core;
using SysMonTool.Server;

namespace SysMonTool;

public partial class MainWindow : Window
{
    private readonly MonitorEngine _engine;
    private readonly LocalServer _server;

    public MainWindow(MonitorEngine engine, LocalServer server)
    {
        InitializeComponent();
        _engine = engine;
        _server = server;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await WebView.EnsureCoreWebView2Async();
            WebView.CoreWebView2?.Navigate(_server.Url);
        }
        catch
        {
            // WebView2 Runtime не установлен — открываем интерфейс в системном браузере
            try
            {
                Process.Start(new ProcessStartInfo(_server.Url) { UseShellExecute = true });
            }
            catch
            {
                MessageBox.Show(
                    "Не удалось запустить встроенный интерфейс.\n" +
                    "Установите WebView2 Runtime (https://developer.microsoft.com/ru-ru/microsoft-edge/webview2/) " +
                    "или откройте вручную: " + _server.Url,
                    "Ошибка запуска интерфейса",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
