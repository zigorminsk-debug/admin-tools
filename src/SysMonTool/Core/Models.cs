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
}

public class Snapshot
{
    public DateTime GeneratedAt { get; set; }
    public List<Issue> Issues { get; set; } = new();
    public SystemStats Stats { get; set; } = new();
}
