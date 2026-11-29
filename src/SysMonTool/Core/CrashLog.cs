using System.IO;
using System.Text;

namespace SysMonTool.Core;

/// <summary>
/// Запись ошибок и сбоев приложения в data/crash.log — чтобы приложение
/// никогда не закрывалось молча, а причина была видна в файле.
/// </summary>
public static class CrashLog
{
    public static void Write(string message, Exception? ex = null)
    {
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "data");
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
              .Append(" ").Append(message).AppendLine();
            if (ex != null)
            {
                sb.Append("  Исключение: ").Append(ex.GetType().FullName)
                  .Append(": ").Append(ex.Message).AppendLine();
                sb.Append(ex.StackTrace ?? "").AppendLine();
                if (ex.InnerException != null)
                {
                    sb.Append("  Внутреннее исключение: ").Append(ex.InnerException.GetType().FullName)
                      .Append(": ").Append(ex.InnerException.Message).AppendLine();
                    sb.Append(ex.InnerException.StackTrace ?? "").AppendLine();
                }
            }
            File.AppendAllText(Path.Combine(dir, "crash.log"), sb.ToString());
        }
        catch
        {
            // Логирование сбоя не должно ломать саму запись лога
        }
    }
}
