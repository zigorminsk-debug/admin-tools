using System.IO;
using System.Text.Json;

namespace SysMonTool.Core;

/// <summary>
/// История в JSON-файле (data/history.json): события проблем, действия администратора
/// и пробы показателей производительности. С авто-обрезкой по количеству и возрасту.
/// </summary>
public class HistoryStore
{
    private const int MaxEntries = 5000;
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private readonly object _lock = new();
    private readonly string _filePath;
    private List<HistoryEntry> _entries = new();

    public HistoryStore(string baseDir)
    {
        var dir = Path.Combine(baseDir, "data");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "history.json");
        Load();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var entries = JsonSerializer.Deserialize<List<HistoryEntry>>(json, RulesStore.JsonOptions);
                if (entries != null)
                    _entries = entries;
            }
        }
        catch
        {
            // Повреждённый файл — начинаем с пустой истории
        }
    }

    public void Add(HistoryEntry entry)
    {
        lock (_lock)
        {
            _entries.Add(entry);
            Prune();
            TrySave();
        }
    }

    public void AddIssue(string title, string source, string detail) =>
        Add(new HistoryEntry { Kind = "issue", Title = title, Source = source, Detail = detail });

    public void AddAction(string title, string source, string output) =>
        Add(new HistoryEntry { Kind = "action", Title = title, Source = source, Output = output });

    public void AddStats(double cpu, double mem, long uptime) =>
        Add(new HistoryEntry { Kind = "stats", Detail = $"cpu={cpu:F1};mem={mem:F1};uptime={uptime}" });

    public List<HistoryEntry> Query(string? kind, int limit)
    {
        lock (_lock)
        {
            return _entries
                .Where(e => kind == null || e.Kind == kind)
                .OrderByDescending(e => e.Timestamp)
                .Take(limit)
                .ToList();
        }
    }

    private void Prune()
    {
        var now = DateTime.Now;
        _entries = _entries
            .Where(e => now - e.Timestamp < MaxAge)
            .OrderByDescending(e => e.Timestamp)
            .Take(MaxEntries)
            .ToList();
    }

    private void TrySave()
    {
        try
        {
            var json = JsonSerializer.Serialize(_entries, RulesStore.JsonOptions);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Не удалось сохранить — история остаётся в памяти
        }
    }
}
