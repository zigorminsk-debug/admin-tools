using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

namespace SysMonTool.Core;

/// <summary>
/// Включение/выключение автозапуска через задачу планировщика на вход в систему
/// (не требует прав администратора для задачи текущего пользователя).
/// </summary>
public static class AutostartManager
{
    private const string TaskName = "SysMonTool";

    public static (bool Ok, string Output) SetAutostart(bool enable)
    {
        var exePath = Assembly.GetEntryAssembly()?.Location ??
                      Path.Combine(AppContext.BaseDirectory, "SysMonTool.exe");

        var psi = new ProcessStartInfo("cmd.exe",
            $"/c schtasks /{(enable ? "create" : "delete")} /tn {TaskName} /{(enable ? $"/tr \"{exePath}\" /sc onlogon /f" : "/f")}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        try
        {
            using var process = Process.Start(psi);
            if (process == null)
                return (false, "Не удалось запустить schtasks.");

            var output = new StringBuilder();
            process.OutputDataReceived += (_, e) => { if (e.Data != null) output.AppendLine(e.Data); };
            process.BeginOutputReadLine();
            if (!process.WaitForExit(15_000))
            {
                try { process.Kill(true); } catch { }
                return (false, "Команда schtasks не завершилась за 15 секунд.");
            }

            var text = output.ToString();
            return process.ExitCode == 0
                ? (true, enable ? $"Автозапуск включён ({TaskName}, при входе в систему)." : "Автозапуск отключён.")
                : (false, $"schtasks завершился с кодом {process.ExitCode}:\n{text}");
        }
        catch (Exception ex)
        {
            return (false, "Ошибка настройки автозапуска: " + ex.Message);
        }
    }
}
