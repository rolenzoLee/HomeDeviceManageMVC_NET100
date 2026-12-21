using System.Net;
using HomeDevice.Infrastructure.Health;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace HomeDeviceManage.IntegrationTests.Health;

/// <summary>健康檢查端點（Cloud Run 啟動 / 存活探測）</summary>
[Collection(PostgresCollection.Name)]
public sealed class HealthCheckTests(PostgresFixture postgres) : IAsyncLifetime
{
    private DeviceAppFactory _factory = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = new DeviceAppFactory(await postgres.CreateMigratedDatabaseAsync(Ct));
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Theory]
    [InlineData("/healthz/live")]
    [InlineData("/healthz/ready")]
    public async Task HealthEndpoint_DatabaseAvailable_ReturnsHealthy(string path)
    {
        var response = await _client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("Healthy");
    }

    [Fact]
    public async Task DatabaseHealthCheck_DatabaseAvailable_ReturnsHealthy()
    {
        await using var db = PostgresFixture.CreateDbContext(await postgres.CreateEmptyDatabaseAsync(Ct), TimeProvider.System);

        var result = await new DatabaseHealthCheck(db).CheckHealthAsync(new HealthCheckContext(), Ct);

        result.Status.ShouldBe(HealthStatus.Healthy);
    }

    [Fact]
    public async Task DatabaseHealthCheck_DatabaseUnreachable_ReturnsUnhealthy()
    {
        // 連到沒有服務的埠，模擬資料庫無法連線
        const string unreachable = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";
        await using var db = PostgresFixture.CreateDbContext(unreachable, TimeProvider.System);

        var result = await new DatabaseHealthCheck(db).CheckHealthAsync(new HealthCheckContext(), Ct);

        result.Status.ShouldBe(HealthStatus.Unhealthy);
    }
}
