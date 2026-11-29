using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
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
                                  VerticalAlignment = VerticalAlignment.Stretch,
                                  Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x12, 0x15, 0x1b)) };
        Root.Children.Add(_webView);
        Loaded += OnLoaded;
    }

    private static void Log(string message)
    {
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "data");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "webview-diag.log"),
                DateTime.Now.ToString("HH:mm:ss") + " " + message + Environment.NewLine);
        }
        catch
        {
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Log("старт инициализации WebView2, URL=" + _server.Url);
            await _webView.EnsureCoreWebView2Async();
            if (_webView.CoreWebView2 == null)
                throw new InvalidOperationException("CoreWebView2 не инициализирован");

            _webView.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess)
                {
                    Log("навигация завершилась ошибкой: " + args.WebErrorStatus);
                    ShowFallback("Не удалось загрузить интерфейс: " + args.Uri +
                                 "\nОшибка навигации: " + args.WebErrorStatus +
                                 "\nОткройте вручную: " + _server.Url);
                }
                else
                {
                    Log("навигация завершена успешно");
                }
            };
            _webView.CoreWebView2.Navigate(_server.Url);
        }
        catch (Exception ex)
        {
            Log("ошибка инициализации WebView2: " + ex.Message);
            ShowFallbackWebView2();
        }
    }

    private void ShowFallback(string message)
    {
        _webView.Visibility = Visibility.Collapsed;
        FallbackMessage.Text = message;
        FallbackMessage.Visibility = Visibility.Visible;
    }

    private void ShowFallbackWebView2()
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
