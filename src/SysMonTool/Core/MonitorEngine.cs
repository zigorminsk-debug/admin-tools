using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using SysMonTool.Fixes;

namespace SysMonTool.Core;

/// <summary>
/// Основной цикл мониторинга: периодически собирает проблемы, объединяет с инструкциями
/// по устранению, ведёт историю, выполняет автоисправления, отправляет оповещения
/// и (при наличии центрального URL) отправляет снимки в центр агрегации.
/// </summary>
public class MonitorEngine
{
    private const int MaxStoredIssues = 500;

    private readonly RulesStore _rules;
    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore;
    private readonly HistoryStore _history;
    private readonly object _lock = new();

    private readonly EventLogCollector _eventLog = null!;
    private readonly ServiceCollector _services = null!;
    private readonly DiskCollector _disks = null!;
    private readonly ServiceManager _serviceManager = new();
    private readonly NetworkCollector _network = null!;
    private readonly StartupCollector _startup = null!;
    private readonly ProcessCollector _processes = null!;
    private readonly PerfCollector _perf = new();

    private List<Issue> _issues = new();
    private SystemStats _stats = new();
    private Timer? _timer;
    private readonly HashSet<Guid> _notifiedIds = new();
    private int _pollsSincePush;

    public MonitorEngine(RulesStore rules, SettingsStore settings, HistoryStore history)
    {
        _rules = rules;
        _settings = settings.Settings;
        _settingsStore = settings;
        _history = history;
        _eventLog = new EventLogCollector(rules, settings.Settings);
        _services = new ServiceCollector(rules, settings.Settings);
        _disks = new DiskCollector(rules, settings.Settings);
        _network = new NetworkCollector(settings.Settings);
        _startup = new StartupCollector(rules);
        _processes = new ProcessCollector(settings.Settings);
    }

    public AppSettings Settings => _settings;

    public void Start() => RestartTimer();

    public void Stop() => _timer?.Dispose();

    public void RestartTimer()
    {
        _timer?.Dispose();
        var interval = Math.Clamp(_settings.PollIntervalSeconds, 2, 300) * 1000;
        _timer = new Timer(Poll, null, 1500, interval);
    }

    private void Poll(object? state)
    {
        try
        {
            lock (_lock)
            {
                if (_settings.MonitorEvents)
                    foreach (var issue in _eventLog.Collect())
                        AddOrUpdate(issue);

                if (_settings.MonitorServices)
                    foreach (var issue in _services.Collect())
                        AddOrUpdate(issue);

                if (_settings.MonitorDisks)
                    foreach (var issue in _disks.Collect())
                        AddOrUpdate(issue);

                if (_settings.MonitorNetwork)
                    foreach (var issue in _network.Collect())
                        AddOrUpdate(issue);

                if (_settings.MonitorStartup)
                    foreach (var issue in _startup.Collect())
                        AddOrUpdate(issue);

                if (_settings.MonitorProcesses)
                    foreach (var issue in _processes.Collect())
                        AddOrUpdate(issue);

                if (_settings.MonitorPerformance)
                {
                    _perf.Sample();
                    AddPerfIssues();
                }

                DetectStorms();
                _stats = BuildStats();
            }

            // Вне секции блокировки: история, оповещения, push
            var fresh = CollectNewCritical();
            foreach (var issue in fresh)
            {
                _history.AddIssue(issue.Title, issue.Source, issue.Message);
                if (_settings.ToastsEnabled)
                    _ = WebhookSender.SendIssueAsync(_settings, issue);
            }

            _history.AddStats(_stats.CpuPercent, _stats.MemoryUsedPercent, _stats.UptimeSeconds);

            _pollsSincePush++;
            if (_settings.CentralUrl.Length > 0 && _pollsSincePush >= 3)
            {
                _pollsSincePush = 0;
                _ = PushSnapshotAsync();
            }
        }
        catch
        {
            // Ошибка опроса — не завершаем мониторинг
        }
    }

    /// <summary>Шторм-детекция: всплеск одинаковых событий за один опрос.</summary>
    private void DetectStorms()
    {
        var fresh = _issues
            .Where(i => i.Timestamp > DateTime.Now.AddMinutes(-1) && i.Status == IssueStatus.Open)
            .GroupBy(i => i.Signature)
            .Where(g => g.Count() >= _settings.StormThreshold)
            .ToList();

        foreach (var group in fresh)
        {
            var issue = group.First();
            var count = group.Count();
            issue.Occurrences = Math.Max(issue.Occurrences, count);
            issue.Message += $"\n[Шторм: за один опрос зафиксировано {count} одинаковых событий]";
        }
    }

    /// <summary>Переполнение производительности по порогам настроек.</summary>
    private void AddPerfIssues()
    {
        if (_perf.CpuPercent >= _settings.CpuPercentThreshold)
        {
            AddOrUpdate(new Issue
            {
                RuleId = "perf-cpu-high",
                Title = "Высокая загрузка CPU",
                Severity = Severity.Warning,
                Category = IssueCategory.Performance,
                Source = "Processor",
                Message = $"Загрузка CPU {_perf.CpuPercent}% (порог {_settings.CpuPercentThreshold}%).",
                Timestamp = DateTime.Now,
                Cause = "Системный процессор перегружен — система тормозит.",
                FixSteps = new List<string>
                {
                    "Откройте диспетчер задач и найдите процесс, потребляющий CPU.",
                    "Завершите или ограничьте процесс, если он не нужен.",
                    "Проверьте, не зациклены ли служб или планировщик задач."
                }
            });
        }

        if (_perf.MemoryUsedPercent >= _settings.MemoryUsedPctThreshold)
        {
            AddOrUpdate(new Issue
            {
                RuleId = "perf-memory-high",
                Title = "Недостаточно свободной памяти",
                Severity = Severity.Warning,
                Category = IssueCategory.Performance,
                Source = "Memory",
                Message = $"Используется память: {_perf.MemoryUsedPercent}% (порог {_settings.MemoryUsedPctThreshold}%).",
                Timestamp = DateTime.Now,
                Cause = "Свободной оперативной памяти мало — возможны тормоза и сбои приложений.",
                FixSteps = new List<string>
                {
                    "Завершите ненужные приложения и браузера с большим числом вкладок.",
                    "Проверьте процессы-«пожиратели» памяти на вкладке «Процессы».",
                    "При необходимости добавить оперативную память."
                }
            });
        }
    }

    private List<Issue> CollectNewCritical()
    {
        lock (_lock)
        {
            var fresh = _issues
                .Where(i => i.Severity == Severity.Critical || i.Severity == Severity.Error)
                .Where(i => !_notifiedIds.Contains(i.Id))
                .ToList();
            foreach (var issue in fresh)
                _notifiedIds.Add(issue.Id);
            return fresh;
        }
    }

    private async Task PushSnapshotAsync()
    {
        try
        {
            var snapshot = GetSnapshot();
            var payload = new AgentSnapshot
            {
                Agent = Environment.MachineName,
                Timestamp = DateTime.Now,
                Snapshot = snapshot
            };
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var content = new StringContent(
                JsonSerializer.Serialize(payload, RulesStore.JsonOptions), Encoding.UTF8, "application/json");
            await http.PostAsync(_settings.CentralUrl, content);
        }
        catch
        {
            // Центр недоступен — игнорируем
        }
    }

    private void AddOrUpdate(Issue issue)
    {
        var existing = _issues.FirstOrDefault(
            i => i.Status != IssueStatus.Fixed && i.Signature == issue.Signature);
        if (existing != null)
        {
            existing.Occurrences++;
            existing.Timestamp = issue.Timestamp;
            if (issue.Message.Length > existing.Message.Length)
                existing.Message = issue.Message;
        }
        else
        {
            _issues.Add(issue);
            if (_issues.Count > MaxStoredIssues)
                _issues = _issues
                    .Where(i => i.Status != IssueStatus.Fixed)
                    .OrderBy(i => i.Timestamp)
                    .TakeLast(MaxStoredIssues)
                    .ToList();
        }
    }

    private SystemStats BuildStats()
    {
        var disks = _settings.MonitorDisks ? _disks.GetDiskInfos() : new List<DiskInfo>();
        var networks = _settings.MonitorNetwork ? _network.GetStatus() : new List<NetworkStatus>();
        var asm = Assembly.GetEntryAssembly();
        var version = asm?.GetName().Version?.ToString() ?? "";
        var informational =
            (asm?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "");

        return new SystemStats
        {
            CpuPercent = _perf.CpuPercent,
            MemoryUsedPercent = _perf.MemoryUsedPercent,
            MemoryTotalMB = _perf.MemoryTotalMB,
            MemoryAvailableMB = _perf.MemoryAvailableMB,
            UptimeSeconds = Environment.TickCount64,
            Version = version,
            BuildNumber = informational,
            Disks = disks,
            Networks = networks
        };
    }

    public Snapshot GetSnapshot()
    {
        lock (_lock)
        {
            return new Snapshot
            {
                GeneratedAt = DateTime.Now,
                Issues = _issues
                    .OrderByDescending(i => i.Severity)
                    .ThenByDescending(i => i.Timestamp)
                    .Select(i => Clone(i))
                    .ToList(),
                Stats = _stats
            };
        }
    }

    public List<ServiceInfo> ListServices() => _serviceManager.ListServices();

    public FixResult StartService(string name)
    {
        var (ok, output) = _serviceManager.Start(name);
        if (ok)
            _history.AddAction($"Запуск службы {name}", name, output);
        return new FixResult(ok, output);
    }

    public bool Acknowledge(Guid id)
    {
        lock (_lock)
        {
            var issue = _issues.FirstOrDefault(i => i.Id == id);
            if (issue == null || issue.Status == IssueStatus.Fixed)
                return false;
            issue.Status = IssueStatus.Acknowledged;
            return true;
        }
    }

    /// <summary>
    /// Выполняет исправление: при наличии разрешения на автоисправление — запускает команду,
    /// иначе просто отмечает проблему исправленной с инструкцией для ручного выполнения.
    /// </summary>
    public FixResult Fix(Guid id)
    {
        Issue? issue = null;
        lock (_lock)
        {
            issue = _issues.FirstOrDefault(i => i.Id == id);
            if (issue == null)
                return new FixResult(false, "Проблема не найдена.");
            if (issue.Status == IssueStatus.Fixed)
                return new FixResult(false, "Проблема уже исправлена.");

            if (issue.AllowAutoFix && !string.IsNullOrWhiteSpace(issue.FixCommand))
            {
                var (ok, output) = FixRunner.Run(issue);
                issue.FixedAt = DateTime.Now;
                issue.FixResult = output;
                issue.Status = IssueStatus.Fixed;
                _history.AddAction($"Автоисправление: {issue.Title}", issue.Source, output);
                return new FixResult(ok, output);
            }

            issue.FixedAt = DateTime.Now;
            issue.FixResult = "Автоисправление для этой проблемы недоступно — выполните шаги вручную.";
            issue.Status = IssueStatus.Fixed;
            _history.AddAction($"Отметка исправлено: {issue.Title}", issue.Source, issue.FixResult);
            return new FixResult(false, issue.FixResult);
        }
    }

    public void SaveSettings()
    {
        // Настройки сохраняются в appsettings.json и перезапускается цикл опроса
        _settingsStore.Save(AppContext.BaseDirectory);
        RestartTimer();
    }

    public List<StartupItem> GetStartupItems() => _startup.GetStartupItems();

    public List<ProcessInfo> GetTopProcesses(int top = 15) => _processes.GetTopProcesses(top);

    public List<HistoryEntry> GetHistory(string? kind, int limit) => _history.Query(kind, limit);

    private static Issue Clone(Issue i) => new()
    {
        Id = i.Id,
        RuleId = i.RuleId,
        Title = i.Title,
        Severity = i.Severity,
        Category = i.Category,
        Source = i.Source,
        EventId = i.EventId,
        Message = i.Message,
        Timestamp = i.Timestamp,
        Status = i.Status,
        Occurrences = i.Occurrences,
        Cause = i.Cause,
        FixSteps = new List<string>(i.FixSteps),
        FixCommand = i.FixCommand,
        AllowAutoFix = i.AllowAutoFix,
        FixedAt = i.FixedAt,
        FixResult = i.FixResult
    };

    public sealed record FixResult(bool Ok, string Output);
}
