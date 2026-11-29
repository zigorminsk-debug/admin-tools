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
                                  VerticalAlignment = VerticalAlignment.Stretch };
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

            // Самопроверка: локальный сервер должен отвечать, иначе навигация не загрузит страницу.
            // Важно: проверяем напрямую, без системы прокси — иначе запрос к 127.0.0.1
            // может идти через прокси-сервер (системный/корпоративный) и не добираться,
            // хотя сервер слушает нормально.
            try
            {
                try
                {
                    Log("системный прокси: " +
                        (System.Net.WebRequest.DefaultWebProxy?.GetProxy(new Uri(_server.Url)).Host ?? "не настроен"));
                }
                catch (Exception px)
                {
                    Log("прокси-диагностика: " + px.Message);
                }

                using var handler = new System.Net.Http.HttpClientHandler { UseProxy = false };
                using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
                var resp = await http.GetAsync(_server.Url);
                Log("самопроверка сервера: HTTP " + (int)resp.StatusCode);
            }
            catch (Exception ex)
            {
                Log("самопроверка сервера FAILED: " + ex.Message);
                ShowFallback("Локальный сервер интерфейса не отвечает.\n" + ex.Message +
                             "\nЗакройте и перезапустите приложение. Если проблема сохраняется, " +
                             "проверьте файл data/webview-diag.log.");
                return;
            }

            // Запуск WebView2 вне системы прокси: Chromium иначе переправляет запрос
            // к 127.0.0.1 через прокси, который не может достучаться до локального сервера.
            var env = await CoreWebView2Environment.CreateAsync(
                null, "--proxy-server=direct:// --proxy-bypass-list=*");
            await _webView.EnsureCoreWebView2Async(env);
            if (_webView.CoreWebView2 == null)
                throw new InvalidOperationException("CoreWebView2 не инициализирован");
            Log("WebView2 инициализирован, версия окружения: " +
                (_webView.CoreWebView2.Environment.BrowserVersionString ?? "?"));

            // Страховка: если навигация не завершается за 8 сек — показываем сообщение,
            // чтобы не оставался белый экран. Воспользуемся UI-диспетчером, чтобы
            // обращаться к элементам из правильного потока.
            var timer = new System.Timers.Timer(8000) { AutoReset = false };

            _webView.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                timer.Stop();
                if (!args.IsSuccess)
                {
                    Log("навигация завершилась ошибкой: " + args.WebErrorStatus);
                    ShowFallback("Не удалось загрузить интерфейс.\nОшибка навигации: " + args.WebErrorStatus +
                                 "\nОткройте вручную: " + _server.Url);
                }
                else
                {
                    Log("навигация завершена успешно");
                }
            };

            // Страховка: если навигация не завершается за 8 сек — показываем сообщение,
            // чтобы не оставался белый экран (обращаемся к UI через Dispatcher)
            timer.Elapsed += (_, _) =>
            {
                Log("таймер: навигация не завершилась за 8 сек");
                Dispatcher.Invoke(() =>
                    ShowFallback("Интерфейс не загрузился за 8 секунд.\n" +
                                 "Проверьте, что приложение не заблокировано антивирусом, " +
                                 "и откройте вручную: " + _server.Url));
            };
            timer.Start();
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
