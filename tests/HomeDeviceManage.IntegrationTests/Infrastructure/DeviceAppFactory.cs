using HomeDevice.Core.Interfaces;
using HomeDevice.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeDeviceManage.IntegrationTests.Infrastructure;

/// <summary>
/// 在記憶體中啟動整個 MVC 應用程式：資料庫換成測試容器裡的獨立資料庫，HA 換成假實作。
/// 維持 Development 環境，啟動時會自動套用 Migration（與本機開發相同的路徑）。
/// </summary>
public sealed class DeviceAppFactory(string connectionString) : WebApplicationFactory<Program>
{
    public FakeHomeAssistantClient HomeAssistant { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHomeAssistantClient>();
            services.AddSingleton<IHomeAssistantClient>(HomeAssistant);

            // 移除原本的 DbContext 設定（含 EF 的設定委派），改連測試資料庫
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        });
    }
}
