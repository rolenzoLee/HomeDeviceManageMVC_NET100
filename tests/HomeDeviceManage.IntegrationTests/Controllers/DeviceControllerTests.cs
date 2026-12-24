using System.Net;
using System.Text.RegularExpressions;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Enums;
using HomeDevice.Core.Interfaces;
using HomeDevice.Infrastructure.Data;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeDeviceManage.IntegrationTests.Controllers;

/// <summary>
/// 透過 HTTP 測試完整流程（Controller → Service → Repository → PostgreSQL）。
/// 每個測試都有自己的資料庫與 Factory，資料彼此隔離。
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed partial class DeviceControllerTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int LivingRoom = 1; // Seed：1F 客廳
    private const int Bedroom = 3; // Seed：2F 房間A

    private DeviceAppFactory _factory = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        // 用空資料庫：由應用程式啟動時（Development）自己套用 Migration
        var connectionString = await postgres.CreateEmptyDatabaseAsync(Ct);
        _factory = new DeviceAppFactory(connectionString);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ---------- Index ----------

    [Fact]
    public async Task Index_NoDevices_ReturnsOkWithEmptyMessage()
    {
        var response = await _client.GetAsync("/Device", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
        html.ShouldContain("id=\"no-devices\"");
        html.ShouldContain("尚無設備");
    }

    [Fact]
    public async Task Index_WithDevices_RendersDeviceTableWithHaStatus()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom, "sensor.living_temp");
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom, "switch.bedroom");
        _factory.HomeAssistant.SetState("sensor.living_temp", "24.5");
        _factory.HomeAssistant.SetState("switch.bedroom", "unavailable");

        var html = await GetHtmlAsync("/Device");

        html.ShouldContain("id=\"device-table\"");
        html.ShouldContain("客廳溫濕度");
        html.ShouldContain("主臥開關");
        html.ShouldContain("data-status=\"Online\"");
        html.ShouldContain("data-status=\"Offline\"");
    }

    [Fact]
    public async Task Index_FilterByType_RendersOnlyMatchingDevices()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var html = await GetHtmlAsync("/Device?Type=SmartSwitch");

        html.ShouldContain("主臥開關");
        html.ShouldNotContain("客廳溫濕度");
    }

    [Fact]
    public async Task Index_FilterByStatus_RendersOnlyMatchingDevices()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom, "sensor.living_temp");
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom, "switch.bedroom");
        _factory.HomeAssistant.SetState("sensor.living_temp", "24.5");
        _factory.HomeAssistant.SetState("switch.bedroom", "unavailable");

        var html = await GetHtmlAsync("/Device?Status=Offline");

        html.ShouldContain("主臥開關");
        html.ShouldNotContain("客廳溫濕度");
    }

    [Fact]
    public async Task Index_FilterByFloor_RendersOnlyThatFloor()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var html = await GetHtmlAsync("/Device?FloorId=2");

        html.ShouldContain("主臥開關");
        html.ShouldNotContain("客廳溫濕度");
    }

    [Fact]
    public async Task Index_FilterWithNoMatch_ShowsNoMatchMessageAndKeepsFilter()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);

        var html = await GetHtmlAsync("/Device?Name=不存在的設備");

        html.ShouldContain("查無符合條件的設備");
        html.ShouldNotContain("id=\"no-devices\"");
        html.ShouldContain("value=\"不存在的設備\"");
    }

    [Fact]
    public async Task Index_HomeAssistantDown_StillReturnsOkWithUnknownStatus()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom, "sensor.living_temp");
        _factory.HomeAssistant.IsAvailable = false;

        var html = await GetHtmlAsync("/Device");

        html.ShouldContain("客廳溫濕度");
        html.ShouldContain("data-status=\"Unknown\"");
    }

    [Fact]
    public async Task Index_SoftDeletedDevice_IsNotRendered()
    {
        var id = await SeedAsync("舊感測器", DeviceType.TempHumiditySensor, LivingRoom);
        await WithServiceAsync(s => s.DeleteAsync(id, Ct));

        var html = await GetHtmlAsync("/Device");

        html.ShouldNotContain("舊感測器");
    }

    [Fact]
    public async Task HomeIndex_ReturnsOk()
    {
        var response = await _client.GetAsync("/", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---------- Details ----------

    [Fact]
    public async Task Details_Existing_ShowsDevice()
    {
        var id = await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom, "sensor.living_temp");

        var html = await GetHtmlAsync($"/Device/Details/{id}");

        html.ShouldContain("客廳溫濕度");
        html.ShouldContain("1F / 客廳");
        html.ShouldContain("sensor.living_temp");
    }

    [Fact]
    public async Task Details_NotFound_Returns404()
    {
        var response = await _client.GetAsync("/Device/Details/9999", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- Create ----------

    [Fact]
    public async Task CreateGet_RendersFormWithSeededRoomsAndAntiforgeryToken()
    {
        var html = await GetHtmlAsync("/Device/Create");

        html.ShouldContain("__RequestVerificationToken");
        html.ShouldContain("<optgroup label=\"3F\">");
        html.ShouldContain("小客廳");
    }

    [Fact]
    public async Task CreatePost_Valid_RedirectsToDetailsAndPersistsWithLog()
    {
        var response = await PostFormAsync("/Device/Create", "/Device/Create", new()
        {
            ["Name"] = "主路由器",
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = LivingRoom.ToString(),
            ["Source"] = nameof(DeviceSource.Manual),
            ["IpAddress"] = "192.168.1.1"
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldStartWith("/Device/Details/");

        var detailsHtml = await GetHtmlAsync(response.Headers.Location.OriginalString);
        detailsHtml.ShouldContain("已新增設備「主路由器」"); // PRG：TempData 訊息
        detailsHtml.ShouldContain("192.168.1.1");

        await WithDbAsync(async db =>
        {
            var device = await db.Devices.SingleAsync(Ct);
            device.ConnectionStatus.ShouldBe(ConnectionStatus.Unknown);
            var log = await db.DeviceLogs.SingleAsync(Ct);
            log.Action.ShouldBe(LogAction.Create);
            log.UserEmail.ShouldBe("developer@localhost"); // 開發環境的固定身分
        });
    }

    [Fact]
    public async Task CreatePost_DuplicateNameInRoom_RerendersFormWithError()
    {
        await SeedAsync("主路由器", DeviceType.Router, LivingRoom);

        var response = await PostFormAsync("/Device/Create", "/Device/Create", new()
        {
            ["Name"] = "主路由器",
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = LivingRoom.ToString(),
            ["Source"] = nameof(DeviceSource.Manual)
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
        html.ShouldContain("此房間已有同名的設備");
    }

    [Fact]
    public async Task CreatePost_MissingName_RerendersFormWithValidationError()
    {
        var response = await PostFormAsync("/Device/Create", "/Device/Create", new()
        {
            ["Name"] = "",
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = LivingRoom.ToString()
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct)).ShouldContain("請輸入設備名稱");
        await WithDbAsync(async db => (await db.Devices.CountAsync(Ct)).ShouldBe(0));
    }

    [Fact]
    public async Task CreatePost_WithoutAntiforgeryToken_Returns400()
    {
        var response = await _client.PostAsync("/Device/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "主路由器",
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = LivingRoom.ToString()
        }), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    // ---------- Edit ----------

    [Fact]
    public async Task EditPost_Valid_UpdatesDeviceAndRedirects()
    {
        var id = await SeedAsync("路由器", DeviceType.Router, LivingRoom);

        var response = await PostFormAsync($"/Device/Edit/{id}", $"/Device/Edit/{id}", new()
        {
            ["Name"] = "主路由器",
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = Bedroom.ToString(),
            ["Source"] = nameof(DeviceSource.Manual)
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        await WithDbAsync(async db =>
        {
            var device = await db.Devices.SingleAsync(Ct);
            device.Name.ShouldBe("主路由器");
            device.RoomId.ShouldBe(Bedroom);
            var log = await db.DeviceLogs.SingleAsync(l => l.Action == LogAction.Update, Ct);
            log.OldValue.ShouldNotBeNull().ShouldContain("路由器");
        });
    }

    [Fact]
    public async Task EditGet_NotFound_Returns404()
    {
        (await _client.GetAsync("/Device/Edit/9999", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- HA 實體區塊顯示 / 隱藏 ----------

    [Fact]
    public async Task CreateGet_DefaultManualSource_HidesHaEntities()
    {
        var html = await GetHtmlAsync("/Device/Create");

        HaEntitiesFieldsetTag(html).ShouldContain("hidden");
    }

    [Fact]
    public async Task EditGet_HomeAssistantDevice_ShowsHaEntities()
    {
        var id = await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom, "sensor.living_room_temperature");

        var html = await GetHtmlAsync($"/Device/Edit/{id}");

        HaEntitiesFieldsetTag(html).ShouldNotContain("hidden");
        html.ShouldContain("sensor.living_room_temperature");
    }

    [Fact]
    public async Task CreatePost_HomeAssistantWithoutEntity_RerendersWithHaEntitiesVisible()
    {
        var response = await PostFormAsync("/Device/Create", "/Device/Create", new()
        {
            ["Name"] = "客廳溫濕度",
            ["Type"] = nameof(DeviceType.TempHumiditySensor),
            ["RoomId"] = LivingRoom.ToString(),
            ["Source"] = nameof(DeviceSource.HomeAssistant)
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
        HaEntitiesFieldsetTag(html).ShouldNotContain("hidden");
        html.ShouldContain("至少需要一個實體 ID");
    }

    // ---------- 網路拓樸 ----------

    [Fact]
    public async Task CreatePost_RouterAndChildPc_DetailsShowUplinkAndDerivedGateway()
    {
        var routerResponse = await PostFormAsync("/Device/Create", "/Device/Create", new()
        {
            ["Name"] = "2F 路由器",
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = Bedroom.ToString(),
            ["Source"] = nameof(DeviceSource.Manual),
            ["Brand"] = "Asus",
            ["Model"] = "RT-AX58U",
            ["LanIpAddress"] = "192.168.50.1",
            ["LanPrefixLength"] = "24",
            ["DhcpRangeStart"] = "192.168.50.10",
            ["DhcpRangeEnd"] = "192.168.50.100"
        });
        routerResponse.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var routerId = int.Parse(routerResponse.Headers.Location!.OriginalString.Split('/').Last());

        var pcResponse = await PostFormAsync("/Device/Create", "/Device/Create", new()
        {
            ["Name"] = "書房電腦",
            ["Type"] = nameof(DeviceType.PC),
            ["RoomId"] = Bedroom.ToString(),
            ["Source"] = nameof(DeviceSource.Manual),
            ["IpAddress"] = "192.168.50.20",
            ["ParentDeviceId"] = routerId.ToString(),
            ["UplinkPort"] = "LAN 1"
        });
        pcResponse.StatusCode.ShouldBe(HttpStatusCode.Redirect);

        var routerHtml = await GetHtmlAsync($"/Device/Details/{routerId}");
        routerHtml.ShouldContain("Asus RT-AX58U");
        routerHtml.ShouldContain("192.168.50.1/24");
        routerHtml.ShouldContain("255.255.255.0");

        var pcHtml = await GetHtmlAsync(pcResponse.Headers.Location!.OriginalString);
        pcHtml.ShouldContain("2F 路由器");
        pcHtml.ShouldContain("連接埠 LAN 1");
        pcHtml.ShouldContain("192.168.50.1"); // 預設閘道 = 上游的 LAN IP
        pcHtml.ShouldNotContain("subnet-warning");
    }

    [Fact]
    public async Task EditGet_ListsOnlyNetworkDevicesAsUplinkOptions()
    {
        await SeedAsync("客廳路由器", DeviceType.Router, LivingRoom);
        var pcId = await SeedAsync("客廳電腦", DeviceType.PC, LivingRoom);

        var html = await GetHtmlAsync($"/Device/Edit/{pcId}");

        var uplinkSelect = Regex.Match(html, "<select[^>]*id=\"ParentDeviceId\"[\\s\\S]*?</select>").Value;
        uplinkSelect.ShouldContain("客廳路由器");
        uplinkSelect.ShouldNotContain("客廳電腦");
    }

    [Fact]
    public async Task CreateGet_LanSettingsHiddenUntilRouterSelected()
    {
        var html = await GetHtmlAsync("/Device/Create");

        Regex.Match(html, "<fieldset[^>]*id=\"lan-settings\"[^>]*>").Value.ShouldContain("hidden");
    }

    [Fact]
    public async Task DeletePost_DeviceWithChildren_StaysOnConfirmPageWithError()
    {
        var routerId = await SeedAsync("客廳路由器", DeviceType.Router, LivingRoom);
        await WithServiceAsync(service => service.CreateAsync(new DeviceInput
        {
            Name = "客廳電腦",
            Type = DeviceType.PC,
            RoomId = LivingRoom,
            ParentDeviceId = routerId
        }, Ct));

        var response = await PostFormAsync($"/Device/Delete/{routerId}", $"/Device/Delete/{routerId}", new());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
        html.ShouldContain("還有 1 台設備接在這台設備下游");
        await WithDbAsync(async db =>
            (await db.Devices.SingleAsync(d => d.Id == routerId, Ct)).IsDeleted.ShouldBeFalse());
    }

    // ---------- Delete ----------

    [Fact]
    public async Task DeleteGet_ShowsConfirmation()
    {
        var id = await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var html = await GetHtmlAsync($"/Device/Delete/{id}");

        html.ShouldContain("確定要刪除這台設備嗎");
        html.ShouldContain("主臥開關");
    }

    [Fact]
    public async Task DeletePost_SoftDeletesAndRedirectsToIndex()
    {
        var id = await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var response = await PostFormAsync($"/Device/Delete/{id}", $"/Device/Delete/{id}", new());

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldBe("/Device");
        var html = await GetHtmlAsync("/Device");
        html.ShouldContain("已刪除設備");
        html.ShouldNotContain("主臥開關");
        await WithDbAsync(async db =>
            (await db.Devices.IgnoreQueryFilters().SingleAsync(Ct)).IsDeleted.ShouldBeTrue());
    }

    // ---------- helpers ----------

    private async Task<string> GetHtmlAsync(string url)
    {
        var response = await _client.GetAsync(url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        // Razor 會把中文編碼成 &#x...; 實體，這裡先還原再比對
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>先 GET 表單頁取得 antiforgery token（cookie 由 HttpClient 保存），再送出表單</summary>
    private async Task<HttpResponseMessage> PostFormAsync(string formUrl, string postUrl, Dictionary<string, string> fields)
    {
        var formHtml = await _client.GetStringAsync(formUrl, Ct);
        var token = AntiforgeryTokenRegex().Match(formHtml);
        token.Success.ShouldBeTrue("表單頁沒有 antiforgery token");
        fields["__RequestVerificationToken"] = token.Groups[1].Value;

        return await _client.PostAsync(postUrl, new FormUrlEncodedContent(fields), Ct);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryTokenRegex();

    /// <summary>取出 HA 實體區塊的開頭標籤，用來檢查有沒有 hidden 屬性</summary>
    private static string HaEntitiesFieldsetTag(string html)
    {
        var match = HaEntitiesFieldsetRegex().Match(html);
        match.Success.ShouldBeTrue("頁面沒有 HA 實體區塊");
        return match.Value;
    }

    [GeneratedRegex("<fieldset[^>]*id=\"ha-entities\"[^>]*>")]
    private static partial Regex HaEntitiesFieldsetRegex();

    private async Task<int> SeedAsync(string name, DeviceType type, int roomId, params string[] entityIds)
    {
        var input = new DeviceInput
        {
            Name = name,
            Type = type,
            RoomId = roomId,
            Source = entityIds.Length > 0 ? DeviceSource.HomeAssistant : DeviceSource.Manual,
            HaEntities = entityIds.Select(id => new HaEntityInput { EntityId = id, Role = HaEntityRole.Temperature }).ToList()
        };

        var id = 0;
        await WithServiceAsync(async service =>
        {
            var result = await service.CreateAsync(input, Ct);
            result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors.Values));
            id = result.Value;
            return result;
        });
        return id;
    }

    private async Task WithServiceAsync<T>(Func<IDeviceService, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IDeviceService>());
    }

    private async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
