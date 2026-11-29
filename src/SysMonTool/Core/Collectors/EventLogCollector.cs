using System.Diagnostics;
using System.Collections.Generic;

namespace SysMonTool.Core;

/// <summary>Считает новые ошибки/предупреждения из журналов System и Application.</summary>
public class EventLogCollector
{
    private const int FirstRunBatch = 300;
    private const int MaxMessageLength = 500;

    private readonly RulesStore _rules;
    private readonly Dictionary<string, long> _lastRecordId = new();

    public EventLogCollector(RulesStore rules) => _rules = rules;

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();
        var query = "*[System[(Type='Error' or Type='Warning' or Type='Critical')]]";

        foreach (var logName in new[] { "System", "Application" })
        {
            try
            {
                var last = _lastRecordId.TryGetValue(logName, out var l) ? l : 0;
                var matches = new List<EventLogEntry>();

                using var eventLogQuery = new EventLogQuery(logName, PathType.LogName, query)
                {
                    TolerateQueryErrors = true
                };
                foreach (EventLogEntry entry in eventLogQuery)
                {
                    if (entry.RecordId > last)
                        matches.Add(entry);
                }

                // Перебираем newest-first; на первом проходе обрабатываем только последние события
                var ordered = matches.OrderByDescending(e => e.RecordId).ToList();
                if (ordered.Count == 0)
                    continue;

                long minRecordId = last;
                if (last == 0 && ordered.Count > FirstRunBatch)
                    minRecordId = ordered[^1].RecordId;

                foreach (var entry in ordered)
                {
                    if (entry.RecordId < minRecordId)
                        break;

                    var type = entry.EntryType.ToString();
                    var rule = _rules.Match(type, entry.EventID, entry.Source ?? "", entry.Message ?? "")
                                 ?? _rules.DefaultRule(type);

                    issues.Add(new Issue
                    {
                        RuleId = rule.Id,
                        Title = rule.Title,
                        Severity = rule.Severity,
                        Category = rule.Category,
                        Source = $"{logName}/{entry.Source}",
                        EventId = entry.EventID,
                        Message = Truncate(entry.Message, MaxMessageLength),
                        Timestamp = entry.TimeGenerated,
                        Cause = rule.Cause,
                        FixSteps = rule.FixSteps,
                        FixCommand = rule.FixCommand,
                        AllowAutoFix = rule.AllowAutoFix
                    });
                }

                _lastRecordId[logName] = ordered[0].RecordId;
            }
            catch
            {
                // Журнал недоступен — пропускаем
            }
        }

        return issues;
    }

    private static string Truncate(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        return text.Length <= max ? text : text[..max] + "…";
    }
}
