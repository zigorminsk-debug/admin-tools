using System.ServiceProcess;

namespace SysMonTool.Core;

/// <summary>Находит остановившиеся автоматические службы.</summary>
public class ServiceCollector
{
    private readonly RulesStore _rules;
    private readonly AppSettings _settings;

    public ServiceCollector(RulesStore rules, AppSettings settings)
    {
        _rules = rules;
        _settings = settings;
    }

    private bool IsIgnored(string serviceName)
    {
        return _settings.IgnoreRules.Any(r =>
            r.Kind?.Equals("service", StringComparison.OrdinalIgnoreCase) == true &&
            !string.IsNullOrEmpty(r.Source) &&
            serviceName.Equals(r.Source, StringComparison.OrdinalIgnoreCase));
    }

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();
        var rule = _rules.GetById("service-stopped");
        if (rule == null)
            return issues;

        foreach (var service in ServiceController.GetServices())
        {
            try
            {
                if (service.Status == ServiceControllerStatus.Running)
                    continue;
                if (service.StartType != ServiceStartMode.Automatic)
                    continue;

                var name = service.DisplayName ?? service.ServiceName ?? "";
                if (IsIgnored(service.ServiceName ?? ""))
                    continue;
                issues.Add(new Issue
                {
                    RuleId = rule.Id,
                    Title = $"Служба остановлена: {name}",
                    Severity = rule.Severity,
                    Category = rule.Category,
                    Source = service.ServiceName ?? name,
                    Message = $"Служба «{name}» имеет тип запуска «Автоматический», но остановлена.",
                    Timestamp = DateTime.Now,
                    Cause = rule.Cause,
                    FixSteps = rule.FixSteps,
                    FixCommand = rule.FixCommand,
                    AllowAutoFix = rule.AllowAutoFix
                });
            }
            catch
            {
                // Служба недоступна — пропускаем
            }
        }
        return issues;
    }
}
