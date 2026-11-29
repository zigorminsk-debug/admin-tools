using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using SysMonTool.Core;

namespace SysMonTool.Fixes;

/// <summary>
/// Исполняет безопасные автоисправления, разрешенные в правилах.
/// Запускается только для проблем с AllowAutoFix = true.
/// </summary>
public static class FixRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static readonly Regex ServiceNamePattern = new(
        "(?:service|служба)\\s*[^:]*:?\\s*([A-Za-z0-9_.\\-$]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static (bool Ok, string Output) Run(Issue issue)
    {
        var command = issue.FixCommand ?? "";

        // Для событий служб (например, Service Control Manager) имя службы находится в сообщении,
        // а не в Source — извлекаем его.
        var serviceName = issue.Source;
        if (issue.Source.Contains('/') && !string.IsNullOrWhiteSpace(issue.Message))
        {
            var match = ServiceNamePattern.Match(issue.Message);
            if (match.Success)
                serviceName = match.Groups[1].Value;
        }

        command = command
            .Replace("{service}", serviceName)
            .Replace("{source}", issue.Source)
            .Replace("{eventId}", issue.EventId?.ToString() ?? "");

        try
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c " + command)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null)
                return (false, "Не удалось запустить команду исправления.");

            var output = new StringBuilder();
            var error = new StringBuilder();
            process.OutputDataReceived += (_, e) => { if (e.Data != null) output.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) error.AppendLine(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit((int)Timeout.TotalMilliseconds))
            {
                try { process.Kill(true); } catch { }
                return (false, "Команда исправления не завершилась за 30 секунд и была прервана.");
            }

            var text = output.ToString();
            if (!string.IsNullOrWhiteSpace(error.ToString()))
                text += (string.IsNullOrWhiteSpace(text) ? "" : "\n") + error;

            return process.ExitCode == 0
                ? (true, string.IsNullOrWhiteSpace(text) ? "Исправление выполнено успешно." : text)
                : (false, $"Команда завершилась с кодом {process.ExitCode}:\n{text}");
        }
        catch (Exception ex)
        {
            return (false, "Ошибка выполнения исправления: " + ex.Message);
        }
    }
}
