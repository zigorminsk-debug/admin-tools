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

            // Пакет ServiceController не имеет WaitForServiceRunning — опрашиваем статус
            for (var i = 0; i < 40; i++)
            {
                Thread.Sleep(500);
                using var check = new ServiceController(name);
                if (check.Status == ServiceControllerStatus.Running)
                    return (true, $"Служба «{name}» запущена.");
            }
            return (false, $"Служба «{name}» не перешла в состояние Running.");
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось запустить службу «{name}»: " + ex.Message);
        }
    }
}
