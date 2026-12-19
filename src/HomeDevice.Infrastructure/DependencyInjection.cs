using HomeDevice.Core.Interfaces;
using HomeDevice.Infrastructure.Data;
using HomeDevice.Infrastructure.Health;
using HomeDevice.Infrastructure.HomeAssistant;
using HomeDevice.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeDevice.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    /// <summary>
    /// 註冊資料庫、Repository 與 Home Assistant 用戶端。
    /// 資料庫供應商只在這裡決定（UseNpgsql），其他供應商相關細節在 DatabaseProviderConventions。
    /// </summary>
    /// <remarks>
    /// 本機開發的連線字串在 appsettings.Development.json（搭配 compose.yaml 的 PostgreSQL）；
    /// 雲端環境以環境變數 ConnectionStrings__Default 提供。
    /// </remarks>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"缺少連線字串 ConnectionStrings:{ConnectionStringName}（可用環境變數 ConnectionStrings__{ConnectionStringName} 設定）");
        }

        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IDeviceRepository, DeviceRepository>();
        services.AddScoped<IRoomRepository, RoomRepository>();

        // 健康檢查：資料庫連線屬於「就緒」檢查（HA 是選用的外部服務，不列入，避免 HA 斷線時網站被判定故障）
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: [HealthCheckTags.Ready]);

        // Home Assistant REST API（設定放在 HomeAssistant 區段，Token 用 User Secrets）
        services.Configure<HomeAssistantOptions>(configuration.GetSection(HomeAssistantOptions.SectionName));
        services.AddHttpClient<IHomeAssistantClient, HomeAssistantClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        return services;
    }
}
