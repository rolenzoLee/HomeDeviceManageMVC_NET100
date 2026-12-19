using HomeDevice.Infrastructure.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace HomeDevice.Infrastructure.Health;

/// <summary>
/// 檢查能否連上資料庫。用於 /healthz/ready：Cloud Run 啟動探測失敗時，新版本不會接到流量。
/// </summary>
internal sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("資料庫連線正常")
                : HealthCheckResult.Unhealthy("無法連線到資料庫");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("資料庫檢查失敗", ex);
        }
    }
}
