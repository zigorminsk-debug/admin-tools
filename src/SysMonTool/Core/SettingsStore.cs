using System.IO;
using System.Text.Json;

namespace SysMonTool.Core;

/// <summary>Загрузка и сохранение настроек в appsettings.json.</summary>
public class SettingsStore
{
    public AppSettings Settings { get; set; } = new();

    public static SettingsStore Load(string baseDir)
    {
        var store = new SettingsStore();
        var path = Path.Combine(baseDir, "appsettings.json");
        if (File.Exists(path))
        {
            try
            {
                var json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, RulesStore.JsonOptions);
                if (settings != null)
                    store.Settings = settings;
            }
            catch
            {
                // Некорректный файл — оставляем defaults
            }
        }
        return store;
    }

    public void Save(string baseDir)
    {
        var path = Path.Combine(baseDir, "appsettings.json");
        var json = JsonSerializer.Serialize(Settings, RulesStore.JsonOptions);
        File.WriteAllText(path, json);
    }
}
