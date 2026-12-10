using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using System.Net;
using HomeDeviceManage.IntegrationTests.Infrastructure;

namespace HomeDeviceManage.IntegrationTests.Controllers;

/// <summary>
/// 每個測試都建立新的 Factory，確保資料彼此隔離
/// </summary>
public sealed class DeviceControllerTests : IAsyncLifetime
{
    private readonly DeviceAppFactory _factory = new();
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Index_NoDevices_ReturnsOkWithEmptyMessage()
    {
        var response = await _client.GetAsync("/Device", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        var html = await response.Content.ReadAsStringAsync(Ct);
        html.ShouldContain("id=\"no-devices\"");
    }

    [Fact]
    public async Task Index_WithDevices_RendersDeviceTableWithHaStatus()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳", "sensor.living_temp");
        await SeedAsync("主臥開關", "Switch", "主臥", "switch.bedroom");
        _factory.HomeAssistant.SetState("sensor.living_temp", "24.5");
        _factory.HomeAssistant.SetState("switch.bedroom", "unavailable");

        var html = await GetHtmlAsync("/Device");

        html.ShouldContain("id=\"device-table\"");
        html.ShouldContain("客廳溫濕度");
        html.ShouldContain("主臥開關");
        html.ShouldContain("<td>Online</td>");
        html.ShouldContain("<td>Offline</td>");
    }

    [Fact]
    public async Task Index_FilterByType_RendersOnlyMatchingDevices()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳");
        await SeedAsync("主臥開關", "Switch", "主臥");

        var html = await GetHtmlAsync("/Device?Type=Switch");

        html.ShouldContain("主臥開關");
        html.ShouldNotContain("客廳溫濕度");
    }

    [Fact]
    public async Task Index_FilterByStatus_RendersOnlyMatchingDevices()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳", "sensor.living_temp");
        await SeedAsync("主臥開關", "Switch", "主臥", "switch.bedroom");
        _factory.HomeAssistant.SetState("sensor.living_temp", "24.5");
        _factory.HomeAssistant.SetState("switch.bedroom", "unavailable");

        var html = await GetHtmlAsync("/Device?Status=Offline");

        html.ShouldContain("主臥開關");
        html.ShouldNotContain("客廳溫濕度");
    }

    [Fact]
    public async Task Index_HomeAssistantDown_StillReturnsOkWithUnknownStatus()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳", "sensor.living_temp");
        _factory.HomeAssistant.IsAvailable = false;

        var html = await GetHtmlAsync("/Device");

        html.ShouldContain("客廳溫濕度");
        html.ShouldContain("<td>Unknown</td>");
    }

    [Fact]
    public async Task Index_SoftDeletedDevice_IsNotRendered()
    {
        var device = await SeedAsync("舊感測器", "Sensor", "客廳");
        device.IsDeleted = true;
        await _factory.Repository.UpdateAsync(device, Ct);

        var html = await GetHtmlAsync("/Device");

        html.ShouldNotContain("舊感測器");
    }

    [Fact]
    public async Task HomeIndex_ReturnsOk()
    {
        var response = await _client.GetAsync("/", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<string> GetHtmlAsync(string url)
    {
        var response = await _client.GetAsync(url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        // Razor 會把中文編碼成 &#x...; 實體，這裡先還原再比對
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
    }

    private Task<Device> SeedAsync(string name, string type, string room, params string[] entityIds) =>
        _factory.Repository.AddAsync(new Device
        {
            Name = name,
            Type = type,
            Room = room,
            HaEntityIds = entityIds.ToList()
        }, Ct);
}
