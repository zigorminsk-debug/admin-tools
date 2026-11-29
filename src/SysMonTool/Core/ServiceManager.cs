using System.ServiceProcess;

namespace SysMonTool.Core;

/// <summary>Перечисление и запуск служб Windows для панели управления.</summary>
public class ServiceManager
{
    public List<ServiceInfo> ListServices()
    {
        var list = new List<ServiceInfo>();
        try
        {
            foreach (var service in ServiceController.GetServices())
            {
                try
                {
                    list.Add(new ServiceInfo
                    {
                        Name = service.ServiceName ?? "",
                        DisplayName = service.DisplayName ?? service.ServiceName ?? "",
                        Status = service.Status.ToString(),
                        StartType = service.StartType.ToString()
                    });
                }
                catch
                {
                    // Служба недоступна — пропускаем
                }
            }
        }
        catch
        {
            // Не хватает прав для перечисления — возвращаем пустой список
        }
        return list;
    }

    /// <summary>Запускает службу по имени. Для некоторых служб требуются права администратора.</summary>
    public (bool Ok, string Output) Start(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return (false, "Имя службы не указано.");

        try
        {
            using var service = new ServiceController(name);
            if (service.Status == ServiceControllerStatus.Running)
                return (false, "Служба уже работает.");

            service.Start();
            service.WaitForServiceRunning(TimeSpan.FromSeconds(20));
            return service.Status == ServiceControllerStatus.Running
                ? (true, $"Служба «{name}» запущена.")
                : (false, $"Служба «{name}» не перешла в состояние Running.");
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось запустить службу «{name}»: " + ex.Message);
        }
    }
}
