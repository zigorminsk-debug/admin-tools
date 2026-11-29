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
    private readonly Dictionary<string, bool> _initialized = new();

    public EventLogCollector(RulesStore rules) => _rules = rules;

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();

        foreach (var logName in new[] { "System", "Application" })
        {
            try
            {
                var last = _lastRecordId.TryGetValue(logName, out var l) ? l : 0;
                var initialized = _initialized.TryGetValue(logName, out var init) && init;

                // EventLog.Entries перебирает события от новых к старым
                var matches = new List<EventLogEntry>();
                long maxRecordId = last;
                var log = new EventLog(logName);
                try
                {
                    foreach (EventLogEntry entry in log.Entries)
                    {
                        if (entry.RecordId <= last)
                            break; // остались только уже обработанные события

                        maxRecordId = Math.Max(maxRecordId, entry.RecordId);
                        if (entry.EntryType != EventLogEntryType.Error &&
                            entry.EntryType != EventLogEntryType.Warning &&
                            entry.EntryType != EventLogEntryType.Critical)
                            continue;
                        matches.Add(entry);
                    }
                }
                finally
                {
                    (log as IDisposable)?.Dispose();
                }

                if (maxRecordId == last)
                    continue;

                // Первый проход — обрабатываем только последние события, чтобы не наводнить интерфейс
                if (!initialized && matches.Count > FirstRunBatch)
                    matches = matches.Take(FirstRunBatch).ToList();

                foreach (var entry in matches)
                {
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

                _lastRecordId[logName] = maxRecordId;
                _initialized[logName] = true;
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
