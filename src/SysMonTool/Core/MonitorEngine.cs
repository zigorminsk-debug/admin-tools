using System.Reflection;
using System.Threading;
using SysMonTool.Fixes;

namespace SysMonTool.Core;

/// <summary>
/// Основной цикл мониторинга: периодически собирает проблемы,
/// объединяет с инструкциями по устранению и предоставляет снимок состояния.
/// </summary>
public class MonitorEngine
{
    private const int MaxStoredIssues = 500;

    private readonly RulesStore _rules;
    private readonly object _lock = new();

    private readonly EventLogCollector _eventLog = null!;
    private readonly ServiceCollector _services = null!;
    private readonly DiskCollector _disks = null!;
    private readonly ServiceManager _serviceManager = new();
    private readonly PerfCollector _perf = new();

    private List<Issue> _issues = new();
    private SystemStats _stats = new();
    private Timer? _timer;

    public MonitorEngine(RulesStore rules)
    {
        _rules = rules;
        _eventLog = new EventLogCollector(rules);
        _services = new ServiceCollector(rules);
        _disks = new DiskCollector(rules);
    }

    public List<ServiceInfo> ListServices() => _serviceManager.ListServices();

    public FixResult StartService(string name)
    {
        var (ok, output) = _serviceManager.Start(name);
        return new FixResult(ok, output);
    }

    public void Start()
    {
        _timer = new Timer(Poll, null, 1500, 10_000);
    }

    public void Stop() => _timer?.Dispose();

    private void Poll(object? state)
    {
        try
        {
            lock (_lock)
            {
                foreach (var issue in _eventLog.Collect())
                    AddOrUpdate(issue);

                foreach (var issue in _services.Collect())
                    AddOrUpdate(issue);

                foreach (var issue in _disks.Collect())
                    AddOrUpdate(issue);

                _perf.Sample();

                _stats = BuildStats();
            }
        }
        catch
        {
            // Ошибка опроса — не завершаем мониторинг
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
        var disks = _disks.GetDiskInfos();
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
            Disks = disks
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
                return new FixResult(ok, output);
            }

            issue.FixedAt = DateTime.Now;
            issue.FixResult = "Автоисправление для этой проблемы недоступно — выполните шаги вручную.";
            issue.Status = IssueStatus.Fixed;
            return new FixResult(false, issue.FixResult);
        }
    }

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
