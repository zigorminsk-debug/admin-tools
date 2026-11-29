using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace SysMonTool.Core;

/// <summary>
/// Отправляет уведомления о критических/ошибочных проблемах по вебхуку
/// (Telegram / Discord / произвольный JSON-эндпоинт). Без блокирования мониторинга.
/// </summary>
public static class WebhookSender
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static Task SendIssueAsync(AppSettings settings, Issue issue)
    {
        if (!settings.WebhookEnabled || string.IsNullOrWhiteSpace(settings.WebhookUrl))
            return Task.CompletedTask;

        return Task.Run(async () =>
        {
            try
            {
                var severity = issue.Severity.ToString();
                var text = $"[{severity}] {issue.Title}\n" +
                           $"Источник: {issue.Source}" +
                           (issue.EventId?.ToString() != null ? $" · событие {issue.EventId}" : "") +
                           "\n" + Truncate(issue.Message, 300);

                object payload;

                // Telegram Simple Bot API: {"chat_id": ..., "text": ...}
                if (settings.WebhookChatId.Length > 0)
                {
                    payload = new { chat_id = settings.WebhookChatId, text };
                }
                else
                {
                    payload = new
                    {
                        text,
                        title = issue.Title,
                        severity,
                        source = issue.Source,
                        message = Truncate(issue.Message, 500),
                        eventId = issue.EventId
                    };
                }

                var json = JsonSerializer.Serialize(payload);
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using var response = await Http.PostAsync(settings.WebhookUrl, content);
            }
            catch
            {
                // Неудачная отправка — не прерываем мониторинг
            }
        });
    }

    private static string Truncate(string text, int max) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= max ? text : text[..max] + "…";
}
