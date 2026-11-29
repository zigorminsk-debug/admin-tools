using System.Diagnostics;

namespace SysMonTool.Core;

/// <summary>Считает процессы: топ по памяти и процессы-«пожиратели» памяти.</summary>
public class ProcessCollector
{
    private readonly AppSettings _settings;

    public ProcessCollector(AppSettings settings) => _settings = settings;

    public List<ProcessInfo> GetTopProcesses(int top = 15)
    {
        try
        {
            return Process.GetProcesses()
                .Select(p =>
                {
                    try
                    {
                        return new ProcessInfo
                        {
                            Name = p.ProcessName,
                            MemoryMb = p.WorkingSet64 / 1024 / 1024,
                            CpuSeconds = (long)p.TotalProcessorTime.TotalSeconds,
                            Id = p.Id
                        };
                    }
                    catch
                    {
                        return null;
                    }
                    finally
                    {
                        // p не диспозабл — оставляем на удаление сборщиком
                    }
                })
                .Where(x => x != null)
                .OrderByDescending(x => x!.MemoryMb)
                .Take(top)
                .ToList();
        }
        catch
        {
            return new List<ProcessInfo>();
        }
    }

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();
        var limitMb = _settings.ProcessMemoryGbThreshold * 1024;

        foreach (var proc in GetTopProcesses(50))
        {
            if (proc.MemoryMb >= limitMb)
            {
                issues.Add(new Issue
                {
                    RuleId = "process-memory-high",
                    Title = $"Процесс использует много памяти: {proc.Name}",
                    Severity = Severity.Warning,
                    Category = IssueCategory.Performance,
                    Source = proc.Name,
                    Message = $"Процесс «{proc.Name}» (PID {proc.Id}) использует {proc.MemoryMb} МБ памяти.",
                    Timestamp = DateTime.Now,
                    Cause = "Один процесс потребляет значительное количество памяти — возможная утечка или просто тяжёлое приложение.",
                    FixSteps = new List<string>
                    {
                        "Проверьте процесс в диспетчере задач: не является ли он нужным.",
                        "Если процесс не нужен — завершите его.",
                        "Если нужен, но память не освобождается — обновлите или переустановите приложение."
                    }
                });
            }
        }
        return issues;
    }
}

public class ProcessInfo
{
    public string Name { get; set; } = "";
    public int Id { get; set; }
    public long MemoryMb { get; set; }
    public long CpuSeconds { get; set; }
}
