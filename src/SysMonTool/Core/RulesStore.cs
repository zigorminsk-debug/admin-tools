using System.IO;
using System.Text.Json;

namespace SysMonTool.Core;

/// <summary>Хранилище правил сопоставления проблем с инструкциями по устранению.</summary>
public class RulesStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public List<Rule> Rules { get; } = new();

    public static RulesStore Load(string baseDir)
    {
        var store = new RulesStore();
        var path = Path.Combine(baseDir, "rules.json");
        if (File.Exists(path))
        {
            try
            {
                var json = File.ReadAllText(path);
                var rules = JsonSerializer.Deserialize<List<Rule>>(json, JsonOptions);
                if (rules != null)
                    store.Rules.AddRange(rules);
            }
            catch
            {
                // Некорректный rules.json — продолжаем с пустым множеством правил
            }
        }
        return store;
    }

    public Rule? GetById(string id) =>
        Rules.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Сопоставляет событие журнала с правилом по сигнатуре.</summary>
    public Rule? Match(string type, int eventId, string source, string message)
    {
        foreach (var rule in Rules)
        {
            if (rule.EventIds.Count > 0 && !rule.EventIds.Contains(eventId.ToString()))
                continue;
            if (rule.Sources.Count > 0 &&
                !rule.Sources.Any(s => s.Equals(source, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (rule.Types.Count > 0 &&
                !rule.Types.Any(t => t.Equals(type, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (rule.Keywords.Count > 0 &&
                !rule.Keywords.Any(k => message.Contains(k, StringComparison.OrdinalIgnoreCase)))
                continue;
            return rule;
        }
        return null;
    }

    /// <summary>Фолбэк-правило для событий, не попавших в базу.</summary>
    public Rule DefaultRule(string type)
    {
        var severity = type.Contains("Critical", StringComparison.OrdinalIgnoreCase)
            ? Severity.Error
            : Severity.Warning;
        return new Rule
        {
            Id = "generic-event",
            Title = "Событие из журнала событий Windows",
            Severity = severity,
            Category = IssueCategory.Event,
            Cause = "Событие зарегистрировано в журнале Windows. Точная причина определена не может автоматически.",
            FixSteps = new List<string>
            {
                "Откройте «Просмотр событий» → панель управления → Администрирование.",
                "Найдите событие с указанным ID, временем и источником.",
                "Проверьте службу или приложение, указанные в событии.",
                "При необходимости обновите драйверы/программное обеспечение указанного источника."
            }
        };
    }
}
