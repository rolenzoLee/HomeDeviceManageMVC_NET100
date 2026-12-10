using HomeDevice.Infrastructure.HomeAssistant;
using HomeDevice.Infrastructure.Repositories;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeDeviceManage.IntegrationTests.Infrastructure;

/// <summary>
/// 在記憶體中啟動整個 MVC 應用程式，並把外部相依（HA、資料儲存）換成測試用實作
/// </summary>
public sealed class DeviceAppFactory : WebApplicationFactory<Program>
{
    public FakeHomeAssistantClient HomeAssistant { get; } = new();

    public InMemoryDeviceRepository Repository { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // 維持預設的 Development 環境，靜態資源（MapStaticAssets）才能正確載入
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHomeAssistantClient>();
            services.AddSingleton<IHomeAssistantClient>(HomeAssistant);

            services.RemoveAll<IDeviceRepository>();
            services.AddSingleton<IDeviceRepository>(Repository);
        });
    }
}
