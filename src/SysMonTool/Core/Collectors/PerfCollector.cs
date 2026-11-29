using System.Diagnostics;

namespace SysMonTool.Core;

/// <summary>Считывает загрузку CPU и использование памяти через счётчики производительности.</summary>
public class PerfCollector
{
    public double CpuPercent { get; private set; }
    public long MemoryTotalMB { get; private set; }
    public long MemoryAvailableMB { get; private set; }

    public void Sample()
    {
        try
        {
            using var cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
            cpu.NextValue(); // первый вызов возвращает 0 — нужен для усреднения
            CpuPercent = Math.Round(cpu.NextValue(), 1);
        }
        catch
        {
            // Счётчик недоступен
        }

        try
        {
            using var total = new PerformanceCounter("Memory", "Total Visible Memory Size", true);
            MemoryTotalMB = (long)total.NextValue();
        }
        catch
        {
        }

        try
        {
            using var avail = new PerformanceCounter("Memory", "Available MBytes", true);
            MemoryAvailableMB = (long)avail.NextValue();
        }
        catch
        {
        }
    }

    public double MemoryUsedPercent =>
        MemoryTotalMB > 0 ? Math.Round((MemoryTotalMB - MemoryAvailableMB) * 100.0 / MemoryTotalMB, 1) : 0;
}
