using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SysMonTool.Core;

namespace SysMonTool.Server;

/// <summary>
/// Минимальный HTTP-сервер на локальном адресе 127.0.0.1 (случайный свободный порт).
/// Served-статические файлы web/ и JSON-API для интерфейса.
/// Использует TcpListener — не требует прав администратора и ACL для префиксов.
/// </summary>
public class LocalServer
{
    private readonly MonitorEngine _engine;
    private readonly string _webDir;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private volatile bool _running;
    private int _port;

    public LocalServer(MonitorEngine engine, string webDir)
    {
        _engine = engine;
        _webDir = webDir;
    }

    public string Url => $"http://127.0.0.1:{_port}/";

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

                // Читаем заголовки запроса до пустой строки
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
        switch (path)
        {
            case "/api/state":
                return Http(200, JsonSerializer.Serialize(_engine.GetSnapshot(), RulesStore.JsonOptions), "application/json");
            case "/" or "/index.html":
                return ServeFile("index.html", "text/html; charset=utf-8");
            case "/app.js":
                return ServeFile("app.js", "application/javascript; charset=utf-8");
            case "/styles.css":
                return ServeFile("styles.css", "text/css; charset=utf-8");
            case "/api/services":
                return Http(200,
                    JsonSerializer.Serialize(_engine.ListServices(), RulesStore.JsonOptions),
                    "application/json");
            default:
                return Http(404, "Not Found", "text/plain");
        }
    }

    private string Post(string path, string body)
    {
        try
        {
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
                default:
                    return Http(404, JsonSerializer.Serialize(new { ok = false, error = "Unknown endpoint" }), "application/json");
            }
        }
        catch (Exception ex)
        {
            return Http(500, JsonSerializer.Serialize(new { ok = false, error = ex.Message }), "application/json");
        }
    }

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
