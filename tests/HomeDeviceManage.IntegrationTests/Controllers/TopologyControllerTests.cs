using System.Net;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Enums;
using HomeDevice.Core.Interfaces;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace HomeDeviceManage.IntegrationTests.Controllers;

/// <summary>網路拓樸頁：Controller → Service → Repository → PostgreSQL</summary>
[Collection(PostgresCollection.Name)]
public sealed class TopologyControllerTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int LivingRoom = 1; // Seed：1F 客廳
    private const int Bedroom = 3; // Seed：2F 房間A

    private DeviceAppFactory _factory = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = new DeviceAppFactory(await postgres.CreateEmptyDatabaseAsync(Ct));
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Index_NoDevices_ShowsEmptyMessage()
    {
        var html = await GetHtmlAsync("/Topology");

        html.ShouldContain("id=\"no-topology\"");
        html.ShouldNotContain("id=\"topology-tree\"");
    }

    [Fact]
    public async Task Index_WithTree_RendersNestedNodesPortsAndUnlinkedDevices()
    {
        var modemId = await SeedAsync(new DeviceInput
        {
            Name = "數據機", Type = DeviceType.Modem, RoomId = LivingRoom, Source = DeviceSource.Manual,
            LanIpAddress = "192.168.213.1", LanPrefixLength = 24
        });
        var switchId = await SeedAsync(new DeviceInput
        {
            Name = "switch1", Type = DeviceType.NetworkSwitch, RoomId = Bedroom, Source = DeviceSource.Manual,
            ParentDeviceId = modemId, UplinkPort = "2"
        });
        var pcId = await SeedAsync(new DeviceInput
        {
            Name = "書房電腦", Type = DeviceType.PC, RoomId = Bedroom, Source = DeviceSource.Manual,
            ParentDeviceId = switchId, UplinkPort = "5", IpAddress = "192.168.213.34"
        });
        var sensorId = await SeedAsync(new DeviceInput
        {
            Name = "客廳溫濕度", Type = DeviceType.TempHumiditySensor, RoomId = LivingRoom, Source = DeviceSource.Manual
        });

        var html = await GetHtmlAsync("/Topology");

        html.ShouldContain("id=\"topology-tree\"");
        html.ShouldContain("共 4 台設備");
        html.ShouldContain("LAN 192.168.213.1/24");
        html.ShouldContain("埠 2");
        html.ShouldContain("192.168.213.34");
        html.ShouldContain("下游 2 台");

        // 巢狀順序：數據機 → switch1 → 書房電腦，溫濕度在「尚未設定上游」區
        var modemAt = html.IndexOf($"data-device-id=\"{modemId}\"", StringComparison.Ordinal);
        var switchAt = html.IndexOf($"data-device-id=\"{switchId}\"", StringComparison.Ordinal);
        var pcAt = html.IndexOf($"data-device-id=\"{pcId}\"", StringComparison.Ordinal);
        var unlinkedAt = html.IndexOf("id=\"unlinked-devices\"", StringComparison.Ordinal);
        var sensorAt = html.IndexOf($"data-device-id=\"{sensorId}\"", StringComparison.Ordinal);
        modemAt.ShouldBeGreaterThan(-1);
        switchAt.ShouldBeGreaterThan(modemAt);
        pcAt.ShouldBeGreaterThan(switchAt);
        unlinkedAt.ShouldBeGreaterThan(pcAt);
        sensorAt.ShouldBeGreaterThan(unlinkedAt);
    }

    [Fact]
    public async Task Layout_HasTopologyNavLink()
    {
        var html = await GetHtmlAsync("/Device");

        html.ShouldContain("href=\"/Topology\"");
    }

    private async Task<string> GetHtmlAsync(string url)
    {
        var response = await _client.GetAsync(url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<int> SeedAsync(DeviceInput input)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDeviceService>().CreateAsync(input, Ct);
        result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors.Values));
        return result.Value;
    }
}
