using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SysMonTool.Core;
using SysMonTool.Server;

namespace SysMonTool;

public partial class MainWindow : Window
{
    private readonly MonitorEngine _engine;
    private readonly LocalServer _server;

    private readonly DispatcherTimer _refreshTimer;
    private readonly HashSet<Guid> _notified = new();

    public MainWindow(MonitorEngine engine, LocalServer server)
    {
        InitializeComponent();
        _engine = engine;
        _server = server;

        _refreshTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _refreshTimer.Tick += (_, _) => RefreshCurrent();

        NavOverview.Click += (_, _) => SelectSection("overview", ViewOverview, "Обзор", NavOverview);
        NavIssues.Click += (_, _) => SelectSection("issues", ViewIssues, "Проблемы", NavIssues);
        NavServices.Click += (_, _) => SelectSection("services", ViewServices, "Сервисы", NavServices);
        NavDisks.Click += (_, _) => SelectSection("disks", ViewDisks, "Диски", NavDisks);
        NavProcesses.Click += (_, _) => SelectSection("processes", ViewProcesses, "Процессы", NavProcesses);
        NavStartup.Click += (_, _) => SelectSection("startup", ViewStartup, "Запуск", NavStartup);
        NavHistory.Click += (_, _) => SelectSection("history", ViewHistory, "История", NavHistory);
        NavSettings.Click += (_, _) => SelectSection("settings", ViewSettings, "Настройки", NavSettings);

        VersionText.Text = "SysMonTool v" + _engine.GetSnapshot().Stats.BuildNumber;
        SelectSection("overview", ViewOverview, "Обзор", NavOverview);
        RefreshCurrent();
        _refreshTimer.Start();
    }

    // ---------- Навигация ----------

    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => RefreshCurrent();

    private string _section = "overview";

    private void SelectSection(string name, FrameworkElement view, string title, Button nav)
    {
        _section = name;
        foreach (var v in new[]
                 {
                     ViewOverview, ViewIssues, ViewServices, ViewDisks, ViewProcesses,
                     ViewStartup, ViewHistory, ViewSettings
                 })
            v.Visibility = ReferenceEquals(v, view) ? Visibility.Visible : Visibility.Collapsed;

        foreach (var b in new[]
                 {
                     NavOverview, NavIssues, NavServices, NavDisks, NavProcesses,
                     NavStartup, NavHistory, NavSettings
                 })
            b.Style = ReferenceEquals(b, nav)
                ? (Style)FindResource("NavBtnActive")
                : (Style)FindResource("NavBtn");

        PageTitle.Text = title;
        if (name == "settings")
            LoadSettingsToUi();
        RefreshCurrent();
    }

    // ---------- Обновление данных ----------

    private void RefreshCurrent()
    {
        try
        {
            switch (_section)
            {
                case "overview": RefreshOverview(); break;
                case "issues": RefreshIssues(); break;
                case "services": RefreshServices(); break;
                case "disks": RefreshDisks(); break;
                case "processes": RefreshProcesses(); break;
                case "startup": RefreshStartup(); break;
                case "history": RefreshHistory(); break;
            }
            RefreshStatus();
        }
        catch
        {
            // Ошибка обновления — не ломаем интерфейс
        }
    }

    private void RefreshStatus()
    {
        var snap = _engine.GetSnapshot();
        var open = snap.Issues.Count(i => i.Status != IssueStatus.Fixed);
        var crit = snap.Issues.Count(i => i.Severity == Severity.Critical);
        StatusText.Text = $"{DateTime.Now:HH:mm:ss} · {snap.Issues.Count} проблем ({open} открыто, {crit} критично) ·" +
                          $" локальный сервер: {_server.Url}";
    }

    private void RefreshOverview()
    {
        var snap = _engine.GetSnapshot();
        var s = snap.Stats;

        CpuText.Text = $"{s.CpuPercent:F0}%";
        CpuBar.Value = Math.Clamp(s.CpuPercent, 0, 100);

        MemText.Text = $"{s.MemoryUsedPercent:F0}%";
        MemBar.Value = Math.Clamp(s.MemoryUsedPercent, 0, 100);

        UptimeText.Text = FormatUptime(s.UptimeSeconds);
        VerText.Text = $"версия {s.Version} · сборка {s.BuildNumber}";

        var open = snap.Issues.Count(i => i.Status == IssueStatus.Open);
        var crit = snap.Issues.Count(i => i.Severity == Severity.Critical && i.Status == IssueStatus.Open);
        OpenIssuesText.Text = open.ToString();
        IssuesHint.Text = $"{crit} критично · всего в журнале {snap.Issues.Count}";
        CritBadge.Visibility = crit > 0 ? Visibility.Visible : Visibility.Collapsed;
        CritBadgeText.Text = $"{crit} критич.";

        NetworkList.Items.Clear();
        foreach (var n in s.Networks)
            NetworkList.Items.Add(MakeNetworkRow(n));

        OverviewDisks.Items.Clear();
        foreach (var d in s.Disks)
            OverviewDisks.Items.Add(MakeDiskRow(d));

        OverviewIssues.Items.Clear();
        foreach (var i in snap.Issues.Take(6))
            OverviewIssues.Items.Add(MakeIssueRow(i));

        // Тосты для новых серьёзных проблем
        if (_notified.Count > 2000)
            _notified.Clear();
        foreach (var issue in snap.Issues)
        {
            if ((issue.Severity == Severity.Critical || issue.Severity == Severity.Error) && _notified.Add(issue.Id))
                ShowToast($"{(issue.Severity == Severity.Critical ? "🔴" : "🟠")} {issue.Title}", isError: true);
        }
    }

    private static string FormatUptime(long sec)
    {
        var d = sec / 86400;
        var h = (sec % 86400) / 3600;
        var m = (sec % 3600) / 60;
        return d > 0 ? $"{d} дн {h} ч" : $"{h} ч {m} мин";
    }

    private Border MakeNetworkRow(NetworkStatus n)
    {
        var b = new Border
        {
            Background = BrushDark,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 6)
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new Border
        {
            Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(n.Ok ? Rgb(61, 200, 110) : Rgb(255, 92, 92)),
            VerticalAlignment = VerticalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = $"{n.Target} — {(n.Ok ? "доступно" : "недоступно")}" +
                   (string.IsNullOrEmpty(n.Message) ? "" : $" ({n.Message})"),
            Foreground = BrushText,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        b.Child = sp;
        return b;
    }

    private Border MakeDiskRow(DiskInfo d)
    {
        var b = new Border
        {
            Background = BrushDark,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 6)
        };
        b.Child = new TextBlock
        {
            Text = $"{d.Drive}: {d.Label} — {d.FreeGB} ГБ свобод. ({d.FreePercent:F0}%)" +
                   (d.PredictFailure ? " · ⚠️ прогноз сбоя" : ""),
            Foreground = new SolidColorBrush(d.PredictFailure
                ? Rgb(255, 143, 120)
                : Rgb(230, 233, 240)),
            VerticalAlignment = VerticalAlignment.Center
        };
        return b;
    }

    private static Color Rgb(int r, int g, int b) => Color.FromRgb((byte)r, (byte)g, (byte)b);

    private static readonly SolidColorBrush BrushDark =
        new(Rgb(23, 28, 38));
    private static readonly SolidColorBrush BrushText =
        new(Rgb(230, 233, 240));
    private static readonly SolidColorBrush BrushMuted =
        new(Rgb(138, 147, 168));
    private static readonly SolidColorBrush BrushDim =
        new(Rgb(170, 178, 197));

    // ---------- Проблемы ----------

    private void RefreshIssues()
    {
        var snap = _engine.GetSnapshot();
        var open = snap.Issues.Count(i => i.Status == IssueStatus.Open);
        var fixedCount = snap.Issues.Count(i => i.Status == IssueStatus.Fixed);
        IssuesSummary.Text = $"Всего в журнале: {snap.Issues.Count} · открыто: {open} · исправлено: {fixedCount}";

        IssuesList.Items.Clear();
        foreach (var i in snap.Issues)
            IssuesList.Items.Add(MakeIssueRow(i));
    }

    private static (Brush Color, string Text) SeverityStyle(Severity sev) => sev switch
    {
        Severity.Critical => (new SolidColorBrush(Rgb(255, 92, 92)), "Критично"),
        Severity.Error => (new SolidColorBrush(Rgb(255, 143, 92)), "Ошибка"),
        Severity.Warning => (new SolidColorBrush(Rgb(255, 209, 102)), "Предупреждение"),
        _ => (new SolidColorBrush(Rgb(92, 200, 255)), "Информация")
    };

    private static string StatusLabel(IssueStatus st) => st switch
    {
        IssueStatus.Open => "Открыта",
        IssueStatus.Acknowledged => "Принята",
        _ => "Исправлена"
    };

    private Border MakeIssueRow(Issue issue)
    {
        var (color, sevText) = SeverityStyle(issue.Severity);

        var root = new Border
        {
            Style = (Style)FindResource("IssueRow"),
            Background = BrushDark,
            BorderBrush = new SolidColorBrush(Rgb(44, 52, 70)),
            BorderThickness = new Thickness(0, 0, 0, 0)
        };

        var strip = new Border
        {
            Width = 4, CornerRadius = new CornerRadius(2),
            Background = color, VerticalAlignment = VerticalAlignment.Stretch
        };

        // Строка: [цветная полоса] | [badge] [заголовок+метки+сообщение] [действия]
        var bodyGrid = new Grid();
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

        var badge = new Border
        {
            Style = (Style)FindResource("Badge"),
            Background = color,
            Margin = new Thickness(0, 0, 8, 0)
        };
        badge.Child = new TextBlock
        {
            Text = sevText, Foreground = Brushes.White, FontSize = 11,
            FontWeight = FontWeights.SemiBold
        };
        bodyGrid.Children.Add(badge);

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock
        {
            Text = issue.Title, Foreground = BrushText,
            FontWeight = FontWeights.SemiBold, FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(new Border
        {
            Style = (Style)FindResource("Badge"),
            Background = new SolidColorBrush(Rgb(44, 52, 70)),
            Margin = new Thickness(8, 0, 0, 0),
            Child = new TextBlock
            {
                Text = StatusLabel(issue.Status), Foreground = BrushDim, FontSize = 11
            }
        });
        if (issue.Occurrences > 1)
            header.Children.Add(new TextBlock
            {
                Text = $" ×{issue.Occurrences}", Foreground = BrushDim, FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });

        var info = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        info.Children.Add(header);
        info.Children.Add(new TextBlock
        {
            Text = $"{issue.Timestamp:HH:mm:ss} · {issue.Source}" +
                   (issue.EventId.HasValue ? $" · событие {issue.EventId}" : ""),
            Foreground = BrushMuted, FontSize = 11
        });
        if (!string.IsNullOrEmpty(issue.Message))
            info.Children.Add(new TextBlock
            {
                Text = issue.Message,
                Foreground = new SolidColorBrush(Rgb(200, 205, 218)),
                FontSize = 12, TextWrapping = TextWrapping.Wrap
            });
        bodyGrid.Children.Add(info);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var details = new StackPanel { Visibility = Visibility.Collapsed };

        var expand = new Button
        {
            Style = (Style)FindResource("Btn"),
            Content = "Подробнее",
            Padding = new Thickness(10, 5, 10, 5)
        };
        expand.Click += (_, _) =>
        {
            var open = details.Visibility == Visibility.Visible;
            details.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            expand.Content = open ? "Подробнее" : "Скрыть";
            if (!open && details.Children.Count == 0)
                FillDetails(details, issue);
        };
        actions.Children.Add(expand);

        var ackBtn = new Button
        {
            Style = (Style)FindResource("Btn"),
            Content = "Принять",
            Padding = new Thickness(10, 5, 10, 5)
        };
        ackBtn.Click += (_, _) =>
        {
            if (_engine.Acknowledge(issue.Id))
                ShowToast($"✔ Принята проблема: {issue.Title}");
            RefreshCurrent();
        };
        actions.Children.Add(ackBtn);

        var fixBtn = new Button
        {
            Style = (Style)FindResource("Btn"),
            Content = issue.AllowAutoFix ? "Автоисправить" : "Отметить исправлено",
            Padding = new Thickness(10, 5, 10, 5)
        };
        fixBtn.Click += (_, _) => FixWithConfirm(issue, fixBtn);
        actions.Children.Add(fixBtn);

        bodyGrid.Children.Add(actions);

        var content = new StackPanel();
        content.Children.Add(bodyGrid);
        content.Children.Add(details);

        var gridRow = new Grid();
        gridRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        gridRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        gridRow.Children.Add(strip);
        gridRow.Children.Add(content);

        root.Child = gridRow;
        return root;
    }

    private void FillDetails(StackPanel details, Issue issue)
    {
        if (!string.IsNullOrEmpty(issue.Cause))
            details.Children.Add(new TextBlock
            {
                Text = "Причина: " + issue.Cause,
                Foreground = new SolidColorBrush(Rgb(200, 205, 218)),
                FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4)
            });
        if (issue.FixSteps.Count > 0)
        {
            details.Children.Add(new TextBlock
            {
                Text = "Как исправить:",
                Foreground = BrushMuted, FontSize = 12, Margin = new Thickness(0, 4, 0, 2)
            });
            for (var k = 0; k < issue.FixSteps.Count; k++)
            {
                details.Children.Add(new TextBlock
                {
                    Text = $"{k + 1}. {issue.FixSteps[k]}",
                    Foreground = new SolidColorBrush(Rgb(200, 205, 218)),
                    FontSize = 12, TextWrapping = TextWrapping.Wrap
                });
            }
        }
        if (!string.IsNullOrEmpty(issue.FixResult))
            details.Children.Add(new TextBlock
            {
                Text = "Результат: " + issue.FixResult,
                Foreground = BrushMuted, FontSize = 12,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            });
    }

    private async void FixWithConfirm(Issue issue, Button btn)
    {
        var steps = issue.FixSteps.Count > 0
            ? string.Join("\n", issue.FixSteps.Select((s, i) => $"{i + 1}. {s}"))
            : "Шаги не определены.";

        var msg = $"Проблема: {issue.Title}\n\nПричина: {issue.Cause}\n\n{steps}";
        if (issue.AllowAutoFix && !string.IsNullOrWhiteSpace(issue.FixCommand))
            msg += "\n\nБудет выполнена автоматическая команда исправления. Продолжить?";
        else
            msg += "\n\nАвтоисправление недоступно — проблема будет отмечена как исправленная," +
                   " пошаговая инструкция остаётся. Продолжить?";

        var res = MessageBox.Show(this, msg, "Подтверждение исправления",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (res != MessageBoxResult.Yes) return;

        try
        {
            btn.IsEnabled = false;
            var result = await Task.Run(() => _engine.Fix(issue.Id));
            btn.IsEnabled = true;
            ShowToast(result.Ok
                ? $"✔ Исправлено: {issue.Title}\n{result.Output}"
                : $"⚠ {issue.Title}: {result.Output}", isError: !result.Ok);
        }
        catch (Exception ex)
        {
            Core.CrashLog.Write("Ошибка автоисправления: " + issue.Title, ex);
            ShowToast($"⚠ Не удалось исправить {issue.Title}: {ex.Message}", isError: true);
        }
        RefreshCurrent();
    }

    // ---------- Секторы данных ----------

    private void RefreshServices()
    {
        ServicesGrid.ItemsSource = _engine.ListServices();
    }

    private void RefreshDisks()
    {
        DisksGrid.ItemsSource = _engine.GetSnapshot().Stats.Disks;
    }

    private void RefreshProcesses()
    {
        ProcessesGrid.ItemsSource = _engine.GetTopProcesses(20);
    }

    private void RefreshStartup()
    {
        StartupGrid.ItemsSource = _engine.GetStartupItems();
    }

    private void RefreshHistory()
    {
        HistoryGrid.ItemsSource = _engine.GetHistory(null, 300);
    }

    // ---------- Настройки ----------

    private void LoadSettingsToUi()
    {
        var s = _engine.Settings;
        ChMonitorEvents.IsChecked = s.MonitorEvents;
        ChMonitorServices.IsChecked = s.MonitorServices;
        ChMonitorDisks.IsChecked = s.MonitorDisks;
        ChMonitorPerf.IsChecked = s.MonitorPerformance;
        ChMonitorNetwork.IsChecked = s.MonitorNetwork;
        ChMonitorStartup.IsChecked = s.MonitorStartup;
        ChMonitorProcesses.IsChecked = s.MonitorProcesses;

        PollIntervalBox.Text = s.PollIntervalSeconds.ToString();
        CpuThresholdBox.Text = s.CpuPercentThreshold.ToString("0.#");
        MemThresholdBox.Text = s.MemoryUsedPctThreshold.ToString("0.#");
        DiskGbBox.Text = s.DiskFreeGbThreshold.ToString("0.#");
        StormBox.Text = s.StormThreshold.ToString();

        ChToasts.IsChecked = s.ToastsEnabled;
        WebhookUrlBox.Text = s.WebhookUrl;
        WebhookChatBox.Text = s.WebhookChatId;
        CentralUrlBox.Text = s.CentralUrl;
        ChAutostart.IsChecked = s.AutostartEnabled;

        RenderIgnoreRules();
    }

    private void RenderIgnoreRules()
    {
        IgnoreList.Items.Clear();
        foreach (var r in _engine.Settings.IgnoreRules)
        {
            var b = new Border
            {
                Style = (Style)FindResource("IssueRow"),
                Background = BrushDark,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var kindText = r.Kind switch
            {
                "source" => "источник",
                "service" => "служба",
                "keyword" => "ключевое",
                _ => "событие"
            };
            var label = r.Kind switch
            {
                "event" => r.EventId.Length > 0 ? r.EventId : r.Source,
                "keyword" => r.Keyword,
                _ => r.Source
            };
            sp.Children.Add(new TextBlock
            {
                Text = $"[{kindText}] {label}",
                Foreground = new SolidColorBrush(Rgb(200, 205, 218)),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12
            });
            var rm = new Button
            {
                Style = (Style)FindResource("Btn"),
                Content = "Удалить",
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(10, 0, 0, 0)
            };
            rm.Click += (_, _) =>
            {
                _engine.Settings.IgnoreRules.Remove(r);
                RenderIgnoreRules();
            };
            sp.Children.Add(rm);
            b.Child = sp;
            IgnoreList.Items.Add(b);
        }
    }

    private void IgnoreAddBtn_Click(object sender, RoutedEventArgs e)
    {
        var value = IgnoreValueBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(value)) return;
        var kind = ((ComboBoxItem)IgnoreKindBox.SelectedItem)?.Content?.ToString()?.ToLowerInvariant();
        var rule = kind switch
        {
            "источник" => new IgnoreRule { Kind = "source", Source = value },
            "служба" => new IgnoreRule { Kind = "service", Source = value },
            "ключевое" => new IgnoreRule { Kind = "keyword", Keyword = value },
            _ => new IgnoreRule { Kind = "event", EventId = value }
        };
        _engine.Settings.IgnoreRules.Add(rule);
        IgnoreValueBox.Text = "";
        RenderIgnoreRules();
    }

    private void SaveSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        var s = _engine.Settings;
        s.MonitorEvents = ChMonitorEvents.IsChecked ?? true;
        s.MonitorServices = ChMonitorServices.IsChecked ?? true;
        s.MonitorDisks = ChMonitorDisks.IsChecked ?? true;
        s.MonitorPerformance = ChMonitorPerf.IsChecked ?? true;
        s.MonitorNetwork = ChMonitorNetwork.IsChecked ?? true;
        s.MonitorStartup = ChMonitorStartup.IsChecked ?? true;
        s.MonitorProcesses = ChMonitorProcesses.IsChecked ?? true;
        s.ToastsEnabled = ChToasts.IsChecked ?? true;

        s.PollIntervalSeconds = ParseInt(PollIntervalBox.Text, 10);
        s.CpuPercentThreshold = ParseDouble(CpuThresholdBox.Text, 95);
        s.MemoryUsedPctThreshold = ParseDouble(MemThresholdBox.Text, 90);
        s.DiskFreeGbThreshold = ParseDouble(DiskGbBox.Text, 5);
        s.StormThreshold = ParseInt(StormBox.Text, 10);

        s.WebhookUrl = WebhookUrlBox.Text.Trim();
        s.WebhookChatId = WebhookChatBox.Text.Trim();
        s.CentralUrl = CentralUrlBox.Text.Trim();

        _engine.SaveSettings();

        var auto = AutostartManager.SetAutostart(s.AutostartEnabled);
        ShowToast(auto.Ok
            ? $"✔ Настройки сохранены. {auto.Output}"
            : $"✔ Настройки сохранены. Автозапуск: {auto.Output}", isError: !auto.Ok);
    }

    private static int ParseInt(string? text, int fallback) =>
        int.TryParse(text, out var v) ? v : fallback;

    private static double ParseDouble(string? text, double fallback) =>
        double.TryParse(text, out var v) ? v : fallback;

    // ---------- Тосты ----------

    private void ShowToast(string text, bool isError = false)
    {
        var b = new Border
        {
            Style = (Style)FindResource("Toast"),
            Padding = new Thickness(14, 10, 14, 10),
            MaxWidth = 420,
            Background = new SolidColorBrush(Rgb(isError ? 45 : 29, isError ? 30 : 36, isError ? 36 : 48)),
            BorderBrush = new SolidColorBrush(Rgb(isError ? 150 : 80, isError ? 60 : 100, isError ? 60 : 120)),
            BorderThickness = new Thickness(1, 1, 1, 1),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        b.Child = new TextBlock
        {
            Text = text,
            Foreground = BrushText,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        };

        ToastCanvas.Children.Insert(0, b);

        var appear = new DoubleAnimation
        {
            From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(200)
        };
        b.BeginAnimation(UIElement.OpacityProperty, appear);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            var fade = new DoubleAnimation
            {
                From = 1, To = 0, Duration = TimeSpan.FromMilliseconds(200)
            };
            fade.Completed += (_, _) => ToastCanvas.Children.Remove(b);
            b.BeginAnimation(UIElement.OpacityProperty, fade);
        }), DispatcherPriority.Normal, TimeSpan.FromSeconds(5));
    }
}
