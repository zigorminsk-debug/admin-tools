using System.IO;
using System.Management;

namespace SysMonTool.Core;

/// <summary>
/// Считает программы автозагрузки (WMI Win32_StartupCommand) и отмечает
/// точки входа, указывающие на недостающие файлы (поломка автозагрузки).
/// </summary>
public class StartupCollector
{
    private readonly RulesStore _rules;

    public StartupCollector(RulesStore rules) => _rules = rules;

    public List<StartupItem> GetStartupItems()
    {
        var items = new List<StartupItem>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_StartupCommand");
            foreach (ManagementObject obj in searcher.Get())
            {
                try
                {
                    items.Add(new StartupItem
                    {
                        Name = obj["Name"]?.ToString() ?? "",
                        Command = obj["Command"]?.ToString() ?? "",
                        Location = obj["Location"]?.ToString() ?? "",
                        User = obj["User"]?.ToString() ?? ""
                    });
                }
                finally
                {
                    obj.Dispose();
                }
            }
        }
        catch
        {
            // WMI недоступно
        }
        return items;
    }

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();
        var rule = _rules.GetById("startup-broken");
        foreach (var item in GetStartupItems())
        {
            if (string.IsNullOrWhiteSpace(item.Command))
                continue;

            var path = ExtractPath(item.Command);
            if (path == null || File.Exists(path))
                continue;

            issues.Add(new Issue
            {
                RuleId = rule?.Id ?? "startup-broken",
                Title = $"Автозагрузка не работает: {item.Name}",
                Severity = Severity.Warning,
                Category = IssueCategory.System,
                Source = item.Location,
                Message = $"Команда автозагрузки «{item.Name}» указывает на отсутствующий файл: {path}",
                Timestamp = DateTime.Now,
                Cause = rule?.Cause ?? "Путь к программе автозагрузки указывает на файл, который больше не существует — например, программа удалена, но запись осталась.",
                FixSteps = (rule?.FixSteps ?? new List<string>
                {
                    "Удалите повреждённую запись автозагрузки (реестр: Run/RunOnce или задача планировщика).",
                    "Переустановите приложение, если оно необходимо."
                })
            });
        }
        return issues;
    }

    private static string? ExtractPath(string command)
    {
        // Косвенный путь: забираем заключительную часть команды до аргументов
        var idx = command.IndexOf('"');
        var start = idx >= 0 ? idx : 0;
        var end = command.IndexOf('"', start + 1);
        var path = end > start ? command[(start + 1)..end] : command.Split(' ')[0];
        if (path.StartsWith('"'))
            path = path.Trim('"');
        var dir = Path.GetDirectoryName(path);
        return dir != null ? path : null;
    }
}

public class StartupItem
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Location { get; set; } = "";
    public string User { get; set; } = "";
}
