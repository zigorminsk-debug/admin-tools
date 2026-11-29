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
            if (_webView.CoreWebView2 == null)
                throw new InvalidOperationException("CoreWebView2 не инициализирован");
            _webView.CoreWebView2.NavigationFailed += (_, args) =>
            {
                // Страница не загрузилась — показываем сообщение, не пряча при этом WebView2
                FallbackMessage.Text =
                    "Не удалось загрузить интерфейс: " + args.Uri +
                    "\nПроверьте, что приложение не заблокировано антивирусом, и откройте вручную: " + _server.Url;
                FallbackMessage.Visibility = Visibility.Visible;
            };
            await _webView.CoreWebView2.NavigateAsync(_server.Url);
        }
        catch
        {
            // WebView2 Runtime не установлен — скрываем неинициализированный WebView2
            // (он отображается как белый экран и перекрывает сообщение) и открываем интерфейс в браузере
            _webView.Visibility = Visibility.Collapsed;
            try
            {
                Process.Start(new ProcessStartInfo(_server.Url) { UseShellExecute = true });
                FallbackMessage.Text =
                    "Встроенная панель недоступна (WebView2 Runtime). Интерфейс открыто в системном браузере: "
                    + _server.Url;
            }
            catch
            {
                FallbackMessage.Text =
                    "Не удалось запустить интерфейс. Установите WebView2 Runtime и откройте вручную: " + _server.Url;
            }
            FallbackMessage.Visibility = Visibility.Visible;
        }
    }
}
