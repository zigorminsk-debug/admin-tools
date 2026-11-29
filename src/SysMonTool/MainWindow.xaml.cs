using System.Diagnostics;
using System.Windows;
using Microsoft.Web.WebView2.Wpf;
using SysMonTool.Core;
using SysMonTool.Server;

namespace SysMonTool;

public partial class MainWindow : Window
{
    private readonly MonitorEngine _engine;
    private readonly LocalServer _server;
    private readonly WebView2 _webView;

    public MainWindow(MonitorEngine engine, LocalServer server)
    {
        InitializeComponent();
        _engine = engine;
        _server = server;
        _webView = new WebView2 { HorizontalAlignment = HorizontalAlignment.Stretch,
                                  VerticalAlignment = VerticalAlignment.Stretch };
        Root.Children.Add(_webView);
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _webView.EnsureCoreWebView2Async();
            _webView.CoreWebView2?.Navigate(_server.Url);
        }
        catch
        {
            // WebView2 Runtime не установлен — открываем интерфейс в системном браузере
            try
            {
                Process.Start(new ProcessStartInfo(_server.Url) { UseShellExecute = true });
                FallbackMessage.Text =
                    "Встроенная панель недоступна (WebView2 Runtime). Интерфейс открыто в системном браузере: "
                    + _server.Url;
                FallbackMessage.Visibility = Visibility.Visible;
            }
            catch
            {
                FallbackMessage.Text =
                    "Не удалось запустить интерфейс. Установите WebView2 Runtime и откройте вручную: " + _server.Url;
                FallbackMessage.Visibility = Visibility.Visible;
            }
        }
    }
}
