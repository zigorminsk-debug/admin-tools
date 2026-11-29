using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SysMonTool.Core;

namespace SysMonTool.Server;

/// <summary>
/// Минимальный HTTP-сервер на локальном адресе 127.0.0.1 (случайный свободный порт).
/// Служит статические файлы web/ и JSON-API для интерфейса. В center-режиме
/// принимает снимки агентов и показывает список агрегированных ПК.
/// Использует TcpListener — не требует прав администратора и ACL для префиксов.
/// </summary>
public class LocalServer
{
    private readonly MonitorEngine _engine;
    private readonly SettingsStore _settingsStore;
    private readonly string _webDir;
    private readonly bool _center;
    private readonly Dictionary<string, AgentSnapshot> _agents = new();
    private readonly object _agentsLock = new();

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private volatile bool _running;
    private int _port;

    public LocalServer(MonitorEngine engine, string webDir, SettingsStore settings, bool center = false)
    {
        _engine = engine;
        _webDir = webDir;
        _settingsStore = settings;
        _center = center;
    }

    public string Url => $"http://127.0.0.1:{_port}/";

    public int Port => _port;

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _cts = new CancellationTokenSource();
        _running = true;

        var thread = new Thread(AcceptLoop) { IsBackground = true };
        thread.Start();
    }

    public void Stop()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
    }

    private void AcceptLoop()
    {
        while (_running)
        {
            try
            {
                var client = _listener!.AcceptTcpClient();
                _ = Task.Run(() => HandleClient(client), _cts?.Token ?? CancellationToken.None);
            }
            catch
            {
                // Listener остановлен или ошибка приёма — завершаем цикл
                break;
            }
        }
    }

    private void HandleClient(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var header = ReadHeader(stream);
                if (header == null)
                    return;

                var lines = header.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                var requestLine = lines[0].Split(' ', 3);
                if (requestLine.Length < 2)
                    return;

                var method = requestLine[0];
                var path = requestLine[1].Split('?')[0];

                var contentLength = 0;
                foreach (var line in lines)
                {
                    var idx = line.IndexOf(':');
                    if (idx > 0 && line[..idx].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(line[(idx + 1)..].Trim(), out contentLength);
                }

                var body = contentLength > 0 ? ReadBody(stream, contentLength) : "";
                var response = Route(method, path, body);
                var bytes = Encoding.UTF8.GetBytes(response);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch
            {
                // Соединение прервано
            }
        }
    }

    private string Route(string method, string path, string body)
    {
        switch (method.ToUpperInvariant())
        {
            case "GET":
                return Get(path);
            case "POST":
                return Post(path, body);
            default:
                return Http(405, "", "text/plain");
        }
    }

    private string Get(string path)
    {
        if (_center)
        {
            switch (path)
            {
                case "/" or "/index.html" or "/center":
                    return ServeFile("center.html", "text/html; charset=utf-8");
                case "/center.js":
                    return ServeFile("center.js", "application/javascript; charset=utf-8");
                case "/api/agents":
                    return Http(200, JsonSerializer.Serialize(GetAgents(), RulesStore.JsonOptions), "application/json");
                default:
                    return Http(404, "Not Found", "text/plain");
            }
        }

        switch (path)
        {
            case "/api/state":
                return Http(200, JsonSerializer.Serialize(_engine.GetSnapshot(), RulesStore.JsonOptions), "application/json");
            case "/api/settings":
                return Http(200, JsonSerializer.Serialize(_settingsStore.Settings, RulesStore.JsonOptions), "application/json");
            case "/api/history":
                return Http(200, JsonSerializer.Serialize(_engine.GetHistory(null, 200), RulesStore.JsonOptions), "application/json");
            case "/api/history/stats":
                return Http(200, JsonSerializer.Serialize(_engine.GetHistory("stats", 120), RulesStore.JsonOptions), "application/json");
            case "/api/startup":
                return Http(200, JsonSerializer.Serialize(_engine.GetStartupItems(), RulesStore.JsonOptions), "application/json");
            case "/api/processes":
                return Http(200, JsonSerializer.Serialize(_engine.GetTopProcesses(), RulesStore.JsonOptions), "application/json");
            case "/api/report":
                return Http(200, BuildReport(), "text/html; charset=utf-8");
            case "/api/export":
                return Http(200, JsonSerializer.Serialize(_engine.GetSnapshot(), RulesStore.JsonOptions), "application/json");
            case "/" or "/index.html":
                return ServeFile("index.html", "text/html; charset=utf-8");
            case "/app.js":
                return ServeFile("app.js", "application/javascript; charset=utf-8");
            case "/styles.css":
                return ServeFile("styles.css", "text/css; charset=utf-8");
            default:
                return Http(404, "Not Found", "text/plain");
        }
    }

    private string Post(string path, string body)
    {
        try
        {
            if (_center)
            {
                if (path == "/api/snapshot" && !string.IsNullOrWhiteSpace(body))
                {
                    using var doc = JsonDocument.Parse(body);
                    var snapshot = JsonSerializer.Deserialize<AgentSnapshot>(doc.RootElement.GetRawText(), RulesStore.JsonOptions);
                    if (snapshot != null && !string.IsNullOrWhiteSpace(snapshot.Agent))
                    {
                        lock (_agentsLock)
                        {
                            _agents[snapshot.Agent] = snapshot;
                        }
                        return Http(200, JsonSerializer.Serialize(new { ok = true }), "application/json");
                    }
                }
                return Http(404, JsonSerializer.Serialize(new { ok = false, error = "Unknown endpoint" }), "application/json");
            }

            var id = Guid.Empty;
            var name = "";
            if (!string.IsNullOrWhiteSpace(body))
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("id", out var idEl))
                    Guid.TryParse(idEl.GetString(), out id);
                if (doc.RootElement.TryGetProperty("name", out var nameEl))
                    name = nameEl.GetString() ?? "";
            }

            switch (path)
            {
                case "/api/ack":
                    return Http(200, JsonSerializer.Serialize(new { ok = _engine.Acknowledge(id) }), "application/json");
                case "/api/fix":
                    var result = _engine.Fix(id);
                    return Http(200, JsonSerializer.Serialize(new { ok = result.Ok, output = result.Output }), "application/json");
                case "/api/service/start":
                    var startResult = _engine.StartService(name);
                    return Http(200, JsonSerializer.Serialize(new { ok = startResult.Ok, output = startResult.Output }), "application/json");
                case "/api/settings":
                    var settings = JsonSerializer.Deserialize<AppSettings>(body, RulesStore.JsonOptions);
                    if (settings != null)
                    {
                        _settingsStore.Settings = settings;
                        _settingsStore.Save(AppContext.BaseDirectory);
                        _engine.SaveSettings();
                    }
                    return Http(200, JsonSerializer.Serialize(new { ok = true }), "application/json");
                case "/api/autostart":
                    var enableArg = false;
                    if (!string.IsNullOrWhiteSpace(body))
                    {
                        using var autoDoc = JsonDocument.Parse(body);
                        if (autoDoc.RootElement.TryGetProperty("enable", out var enableEl))
                        {
                            if (enableEl.ValueKind == JsonValueKind.True) enableArg = true;
                            else if (enableEl.ValueKind == JsonValueKind.String)
                                enableArg = enableEl.GetString() == "true";
                        }
                    }
                    var autoResult = AutostartManager.SetAutostart(enableArg);
                    if (autoResult.Ok)
                        _engine.Settings.AutostartEnabled = enableArg;
                    return Http(200, JsonSerializer.Serialize(new { ok = autoResult.Ok, output = autoResult.Output }), "application/json");
                default:
                    return Http(404, JsonSerializer.Serialize(new { ok = false, error = "Unknown endpoint" }), "application/json");
            }
        }
        catch (Exception ex)
        {
            return Http(500, JsonSerializer.Serialize(new { ok = false, error = ex.Message }), "application/json");
        }
    }

    private List<object> GetAgents()
    {
        lock (_agentsLock)
        {
            return _agents.Values
                .OrderByDescending(a => a.Timestamp)
                .Select(a => new
                {
                    name = a.Agent,
                    lastSeen = a.Timestamp,
                    issues = a.Snapshot?.Issues?.Count ?? 0,
                    critical = a.Snapshot?.Issues?.Count(i => i.Severity == Severity.Critical) ?? 0,
                    errors = a.Snapshot?.Issues?.Count(i => i.Severity == Severity.Error) ?? 0,
                    cpu = a.Snapshot?.Stats?.CpuPercent ?? 0,
                    version = a.Snapshot?.Stats?.BuildNumber ?? ""
                })
                .ToList<object>();
        }
    }

    private string BuildReport()
    {
        var snap = _engine.GetSnapshot();
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\">")
          .Append("<title>Отчёт системного монитора — ")
          .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
          .Append("</title>")
          .Append("<style>body{font-family:'Segoe UI',sans-serif;margin:32px;background:#12151b;color:#e6e9f0}"
                  + "h1{font-size:22px}h2{font-size:17px;margin-top:28px;color:#4c8dff}"
                  + "table{border-collapse:collapse;width:100%;font-size:13px}"
                  + "td,th{border:1px solid #2c3446;padding:8px 10px;text-align:left}"
                  + ".crit{color:#ff9a9a}.err{color:#ffb28a}.warn{color:#ffd98a}"
                  + ".meta{color:#8a93a8;font-size:13px;margin-bottom:16px}"
                  + "</style></head><body>");
        sb.Append("<h1>Отчёт системного монитора</h1>")
          .Append("<div class=\"meta\">ПК: ").Append(Environment.MachineName)
          .Append(" · собрано: ").Append(snap.Stats.BuildNumber)
          .Append(" · время: ").Append(snap.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss"))
          .Append("</div>");

        sb.Append("<h2>Сводка</h2><table><tr><th>Показатель</th><th>Значение</th></tr>")
          .Append($"<tr><td>CPU</td><td>{snap.Stats.CpuPercent}%</td></tr>")
          .Append($"<tr><td>Память</td><td>{snap.Stats.MemoryUsedPercent}%</td></tr>")
          .Append($"<tr><td>Время работы</td><td>{snap.Stats.UptimeSeconds / 3600} ч</td></tr>")
          .Append($"<tr><td>Диски</td><td>{string.Join(", ", snap.Stats.Disks.Select(d => $"{d.Drive}: {d.FreeGB} ГБ свобод."))}</td></tr>")
          .Append("</table>");

        sb.Append("<h2>Проблемы</h2>");
        if (snap.Issues.Count == 0)
        {
            sb.Append("<p>Проблем не найдено.</p>");
        }
        else
        {
            sb.Append("<table><tr><th>Время</th><th>Серьёзность</th><th>Проблема</th><th>Источник</th><th>Сообщение</th></tr>");
            foreach (var issue in snap.Issues)
            {
                var cls = issue.Severity switch
                {
                    Severity.Critical => "crit",
                    Severity.Error => "err",
                    _ => "warn"
                };
                sb.Append("<tr><td>").Append(issue.Timestamp.ToString("HH:mm:ss"))
                  .Append("</td><td class=\"").Append(cls).Append("\">").Append(issue.Severity)
                  .Append("</td><td>").Append(EscapeHtml(issue.Title))
                  .Append("</td><td>").Append(EscapeHtml(issue.Source))
                  .Append("</td><td>").Append(EscapeHtml(issue.Message))
                  .Append("</td></tr>");
            }
            sb.Append("</table>");
        }

        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string EscapeHtml(string? text) =>
        string.IsNullOrEmpty(text) ? "" :
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private string ServeFile(string fileName, string contentType)
    {
        var path = Path.Combine(_webDir, fileName);
        if (!File.Exists(path))
            return Http(404, "Not Found", "text/plain");
        return Http(200, File.ReadAllText(path), contentType);
    }

    private static string Http(int status, string body, string contentType)
    {
        var statusText = status switch
        {
            200 => "OK",
            404 => "Not Found",
            405 => "Method Not Allowed",
            500 => "Internal Server Error",
            _ => "Status"
        };
        var headers = $"HTTP/1.1 {status} {statusText}\r\nContent-Type: {contentType}\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n";
        return headers + body;
    }

    private static string? ReadHeader(Stream stream)
    {
        var sb = new StringBuilder();
        int prev = -1;
        int crlfCount = 0;
        while (true)
        {
            var b = stream.ReadByte();
            if (b < 0)
                return null;
            sb.Append((char)b);
            if (b == 10)
            {
                if (prev == 13)
                    crlfCount++;
                else
                    crlfCount = 0;
            }
            else
            {
                crlfCount = 0;
            }
            prev = b;
            if (crlfCount == 2)
                return sb.ToString();
        }
    }

    private static string ReadBody(Stream stream, int length)
    {
        var buffer = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var read = stream.Read(buffer, offset, length - offset);
            if (read <= 0)
                break;
            offset += read;
        }
        return Encoding.UTF8.GetString(buffer, 0, offset);
    }
}
