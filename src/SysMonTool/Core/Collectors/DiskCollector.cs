using System.IO;
using System.Management;

namespace SysMonTool.Core;

/// <summary>Проверяет диски: свободное место и SMART-прогноз отказа.</summary>
public class DiskCollector
{
    private readonly RulesStore _rules;
    private readonly AppSettings _settings;

    public DiskCollector(RulesStore rules, AppSettings settings)
    {
        _rules = rules;
        _settings = settings;
    }

    public List<DiskInfo> GetDiskInfos()
    {
        var infos = new List<DiskInfo>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                    continue;
                var total = drive.TotalSize;
                var free = drive.AvailableFreeSpace;
                infos.Add(new DiskInfo
                {
                    Drive = drive.Name,
                    Label = drive.VolumeLabel,
                    TotalGB = total / 1024 / 1024 / 1024,
                    FreeGB = free / 1024 / 1024 / 1024,
                    FreePercent = total > 0 ? free * 100.0 / total : 0
                });
            }
        }
        catch
        {
            // Пропускаем
        }
        return infos;
    }

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();
        var disks = GetDiskInfos();

        var lowSpaceRule = _rules.GetById("disk-low-space");
        foreach (var disk in disks)
        {
            if (lowSpaceRule != null &&
                (disk.FreeGB < _settings.DiskFreeGbThreshold || disk.FreePercent < _settings.DiskFreePctThreshold))
            {
                issues.Add(new Issue
                {
                    RuleId = lowSpaceRule.Id,
                    Title = $"Диск {disk.Drive} заполнен",
                    Severity = disk.FreePercent < 5 ? Severity.Error : Severity.Warning,
                    Category = lowSpaceRule.Category,
                    Source = disk.Drive,
                    Message = $"На диске {disk.Drive} свободно {disk.FreeGB} ГБ ({disk.FreePercent:F1}%).",
                    Timestamp = DateTime.Now,
                    Cause = lowSpaceRule.Cause,
                    FixSteps = lowSpaceRule.FixSteps,
                    AllowAutoFix = lowSpaceRule.AllowAutoFix
                });
            }
        }

        issues.AddRange(CollectSmartPredictions(disks));
        return issues;
    }

    private IEnumerable<Issue> CollectSmartPredictions(List<DiskInfo> disks)
    {
        var issues = new List<Issue>();
        var rule = _rules.GetById("disk-predict-failure");
        if (rule == null)
            return issues;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT * FROM MSStorageDriver_FailurePredictStatus");
            foreach (ManagementObject obj in searcher.Get())
            {
                try
                {
                    var predict = obj["PredictFailure"];
                    if (predict == null || !IsTruthy(predict))
                        continue;

                    var device = obj["InstanceName"]?.ToString() ?? obj["DeviceID"]?.ToString() ?? "";
                    var disk = disks.FirstOrDefault(d =>
                        d.Drive.TrimEnd('\\').EndsWith(device.Split('#')[0], StringComparison.OrdinalIgnoreCase));
                    if (disk != null)
                        disk.PredictFailure = true;

                    var details = ReadSmartDetails(device);
                    issues.Add(new Issue
                    {
                        RuleId = rule.Id,
                        Title = $"Предупреждение SMART: отказ диска {device}",
                        Severity = Severity.Critical,
                        Category = rule.Category,
                        Source = device,
                        Message = "SMART-датчик сообщает о вероятном отказе диска." +
                                  (details.Length > 0 ? "\n" + details : ""),
                        Timestamp = DateTime.Now,
                        Cause = rule.Cause,
                        FixSteps = rule.FixSteps,
                        AllowAutoFix = rule.AllowAutoFix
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
            // WMI/SMART недоступно — пропускаем
        }
        return issues;
    }

    /// <summary>Детальные SMART-атрибуты диска (best-effort, зависят от поставщика накопителя).</summary>
    private static string ReadSmartDetails(string device)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT * FROM MSStorageDriver_FailurePredictData");
            foreach (ManagementObject obj in searcher.Get())
            {
                try
                {
                    var instance = obj["InstanceName"]?.ToString() ?? "";
                    if (!instance.Contains(device.Split('#')[0], StringComparison.OrdinalIgnoreCase))
                        continue;

                    var parts = new List<string>();
                    foreach (ManagementPropertyData prop in obj.Properties)
                    {
                        if (prop.Value == null || prop.IsNull)
                            continue;
                        // Raw-значения — самые информативные для диагностики
                        if (prop.Name.StartsWith("Raw", StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.Contains("Count", StringComparison.OrdinalIgnoreCase))
                        {
                            parts.Add($"{prop.Name}={prop.Value}");
                        }
                    }
                    return parts.Count > 0 ? string.Join(", ", parts.Take(12)) : "";
                }
                finally
                {
                    obj.Dispose();
                }
            }
        }
        catch
        {
        }
        return "";
    }

    private static bool IsTruthy(object value) => value switch
    {
        bool b => b,
        byte by => by != 0,
        uint u => u != 0,
        _ => false
    };
}
