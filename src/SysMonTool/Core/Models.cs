using System.Text.Json.Serialization;

namespace SysMonTool.Core;

public enum Severity
{
    Info,
    Warning,
    Error,
    Critical
}

public enum IssueCategory
{
    Event,
    Service,
    Disk,
    Performance,
    System
}

public enum IssueStatus
{
    Open,
    Acknowledged,
    Fixed
}

/// <summary>Правило сопоставления события/проблемы со страницей устранения.</summary>
public class Rule
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public Severity Severity { get; set; } = Severity.Warning;
    public IssueCategory Category { get; set; } = IssueCategory.Event;

    public List<string> EventIds { get; set; } = new();
    public List<string> Sources { get; set; } = new();
    public List<string> Types { get; set; } = new();
    public List<string> Keywords { get; set; } = new();

    public string Cause { get; set; } = "";
    public List<string> FixSteps { get; set; } = new();
    public string? FixCommand { get; set; }
    public bool AllowAutoFix { get; set; }
}

/// <summary>Найденная проблема в системе.</summary>
public class Issue
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string RuleId { get; set; } = "";
    public string Title { get; set; } = "";
    public Severity Severity { get; set; }
    public IssueCategory Category { get; set; }
    public string Source { get; set; } = "";
    public int? EventId { get; set; }
    public string Message { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public IssueStatus Status { get; set; } = IssueStatus.Open;
    public int Occurrences { get; set; } = 1;
    public string Cause { get; set; } = "";
    public List<string> FixSteps { get; set; } = new();
    public string? FixCommand { get; set; }
    public bool AllowAutoFix { get; set; }
    public DateTime? FixedAt { get; set; }
    public string? FixResult { get; set; }

    public string Signature => $"{RuleId}|{EventId}|{Source}";
}

/// <summary>Сведения о службе системы для панели управления службами.</summary>
public class ServiceInfo
{
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Status { get; set; } = "";
    public string StartType { get; set; } = "";
}

/// <summary>Правило игнорирования шума (события, источники, службы).</summary>
public class IgnoreRule
{
    public string Kind { get; set; } = "event"; // event | source | service | keyword
    public string EventId { get; set; } = "";
    public string Source { get; set; } = "";
    public string Keyword { get; set; } = "";
}

/// <summary>Пользовательские настройки приложения (appsettings.json).</summary>
public class AppSettings
{
    public int PollIntervalSeconds { get; set; } = 10;
    public double DiskFreeGbThreshold { get; set; } = 5;
    public double DiskFreePctThreshold { get; set; } = 10;
    public double CpuPercentThreshold { get; set; } = 95;
    public double MemoryUsedPctThreshold { get; set; } = 90;
    public double ProcessMemoryGbThreshold { get; set; } = 1.5;
    public int StormThreshold { get; set; } = 10;

    public bool MonitorEvents { get; set; } = true;
    public bool MonitorServices { get; set; } = true;
    public bool MonitorDisks { get; set; } = true;
    public bool MonitorPerformance { get; set; } = true;
    public bool MonitorNetwork { get; set; } = true;
    public bool MonitorStartup { get; set; } = true;
    public bool MonitorProcesses { get; set; } = true;

    public bool ToastsEnabled { get; set; } = true;
    public bool WebhookEnabled { get; set; }
    public string WebhookUrl { get; set; } = "";
    public string WebhookChatId { get; set; } = "";

    public List<string> NetworkTargets { get; set; } = new() { "8.8.8.8", "github.com" };

    public bool AutostartEnabled { get; set; }
    public string CentralUrl { get; set; } = "";

    public List<IgnoreRule> IgnoreRules { get; set; } = new();
}

/// <summary>Запись журнала истории (проблемы, действия, пробы показателей).</summary>
public class HistoryEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Kind { get; set; } = ""; // issue | action | stats
    public string Title { get; set; } = "";
    public string Source { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Output { get; set; } = "";
}

/// <summary>Снимок агента для центра агрегации.</summary>
public class AgentSnapshot
{
    public string Agent { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public Snapshot Snapshot { get; set; } = new();
}

public class DiskInfo
{
    public string Drive { get; set; } = "";
    public string Label { get; set; } = "";
    public long TotalGB { get; set; }
    public long FreeGB { get; set; }
    public double FreePercent { get; set; }
    public bool PredictFailure { get; set; }
}

public class SystemStats
{
    public double CpuPercent { get; set; }
    public double MemoryUsedPercent { get; set; }
    public long MemoryTotalMB { get; set; }
    public long MemoryAvailableMB { get; set; }
    public long UptimeSeconds { get; set; }
    public string Version { get; set; } = "";
    public string BuildNumber { get; set; } = "";
    public List<DiskInfo> Disks { get; set; } = new();
    public List<NetworkStatus> Networks { get; set; } = new();
}

/// <summary>Статус проверки сетевой цели.</summary>
public class NetworkStatus
{
    public string Target { get; set; } = "";
    public bool Ok { get; set; }
    public string Message { get; set; } = "";
}

public class Snapshot
{
    public DateTime GeneratedAt { get; set; }
    public List<Issue> Issues { get; set; } = new();
    public SystemStats Stats { get; set; } = new();
}
