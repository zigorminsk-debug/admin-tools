using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SysMonTool.Core;

/// <summary>
/// Проверяет доступность сетевых целей: ping по IP, TCP-порт по «host:port»,
/// состояние сетевых адаптеров.
/// </summary>
public class NetworkCollector
{
    private readonly AppSettings _settings;

    public NetworkCollector(AppSettings settings) => _settings = settings;

    /// <summary>Текущий статус всех проверяемых целей.</summary>
    public List<NetworkStatus> GetStatus()
    {
        var statuses = new List<NetworkStatus>();
        foreach (var target in _settings.NetworkTargets.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            var ok = false;
            var message = "";
            if (TryPing(target, out var pingOk, out var pingMsg))
            {
                ok = pingOk;
                message = pingMsg;
            }
            else if (TryTcp(target, out var tcpOk, out var tcpMsg))
            {
                ok = tcpOk;
                message = tcpMsg;
            }
            statuses.Add(new NetworkStatus { Target = target, Ok = ok, Message = message });
        }
        return statuses;
    }

    public IEnumerable<Issue> Collect()
    {
        var issues = new List<Issue>();

        // Состояние адаптеров
        var anyUp = false;
        try
        {
            foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                    nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                {
                    anyUp = true;
                    break;
                }
            }
        }
        catch
        {
        }

        if (!anyUp)
        {
            issues.Add(new Issue
            {
                RuleId = "network-adapters-down",
                Title = "Нет активных сетевых адаптеров",
                Severity = Severity.Error,
                Category = IssueCategory.Performance,
                Source = "Network",
                Message = "Не найдены сетевые адаптеры в состоянии Up.",
                Timestamp = DateTime.Now,
                Cause = "Системный адаптер отключён или не настроен. Проверьте настройки сети и физическое подключение.",
                FixSteps = new List<string>
                {
                    "Проверьте состояние сетевых адаптеров в «Сетевые подключения» (ncpa.cpl).",
                    "Включите адаптер или переподключите кабель/Wi-Fi.",
                    "Перезапустите сетевую службу и маршрутизатор, если проблема на нескольких устройствах."
                }
            });
        }

        foreach (var status in GetStatus())
        {
            if (!status.Ok)
                issues.Add(MakeIssue(status.Target, status.Message));
        }

        return issues;
    }

    private static Issue MakeIssue(string target, string message) => new()
    {
        RuleId = "network-target-down",
        Title = $"Недоступна сетевая цель: {target}",
        Severity = Severity.Error,
        Category = IssueCategory.Performance,
        Source = "Network",
        Message = message,
        Timestamp = DateTime.Now,
        Cause = "Не удалось достичь цели по сети. Это может быть проблема сетевого подключения, маршрута или услуги на целевом хосте.",
        FixSteps = new List<string>
        {
            "Проверьте доступность локальной сети (ping другого адреса в той же сети).",
            "Проверьте настройки DNS и прокси в системе.",
            "Проверьте маршрут: tracert <цель> (если цель — host).",
            "Убедитесь, что на целевом хосте работает нужная услуга (порт)."
        }
    };

    private static bool TryPing(string target, out bool ok, out string message)
    {
        ok = false;
        message = "";
        try
        {
            if (IPAddress.TryParse(target, out _))
            {
                using var ping = new Ping();
                var reply = ping.Send(target, 3000);
                ok = reply.Status == IPStatus.Success;
                message = ok ? "" : $"Ping {target} не выполнен: {reply.Status}.";
                return true;
            }
        }
        catch (Exception ex)
        {
            message = $"Ping {target} прерван: {ex.Message}";
            return true;
        }
        return false;
    }

    private static bool TryTcp(string target, out bool ok, out string message)
    {
        ok = false;
        message = "";
        var idx = target.LastIndexOf(':');
        if (idx <= 0 || idx == target.Length - 1)
            return false;

        var host = target[..idx];
        var port = int.TryParse(target[(idx + 1)..], out var p) ? p : 0;
        if (port == 0)
            return false;

        try
        {
            using var client = new TcpClient();
            var connect = client.BeginConnect(host, port, null, null);
            if (!connect.AsyncWaitHandle.WaitOne(3000))
            {
                message = $"Связь {host}:{port} не установлена (таймаут 3 с).";
                return true;
            }
            client.EndConnect(connect);
            ok = client.Connected;
            message = ok ? "" : $"Соединение с {host}:{port} не установлено.";
            return true;
        }
        catch (Exception ex)
        {
            message = $"Соединение с {host}:{port} не установлено: {ex.Message}";
            return true;
        }
    }
}
