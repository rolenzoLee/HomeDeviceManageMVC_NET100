using System.Net;
using System.Text.RegularExpressions;
using HomeDevice.Core.Enums;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using HomeDeviceManageMVC_NET100.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace HomeDeviceManage.IntegrationTests.Security;

/// <summary>從 IAP token 到異動紀錄：操作者一路寫進資料庫並顯示在詳細頁</summary>
[Collection(PostgresCollection.Name)]
public sealed partial class AuditOperatorTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string LivingRoom = "1"; // Seed：1F 客廳

    private readonly TestIap _iap = new();
    private string _connectionString = null!;
    private DeviceAppFactory _factory = null!;
    private WebApplicationFactory<Program> _production = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateMigratedDatabaseAsync(Ct);
        _factory = new DeviceAppFactory(_connectionString);
        _production = _iap.CreateHost(_factory, "Production", _connectionString);
        _client = _production.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _production.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task CreateEditDelete_RecordsWhoDidIt()
    {
        var created = await PostFormAsync("/Device/Create", "alice@example.com", "路由器");
        created.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var detailsUrl = created.Headers.Location!.OriginalString;
        var id = detailsUrl.Split('/')[^1];

        (await PostFormAsync($"/Device/Edit/{id}", "bob@example.com", "主路由器")).StatusCode.ShouldBe(HttpStatusCode.Redirect);

        var details = await (await SendAsync(HttpMethod.Get, detailsUrl, "bob@example.com")).Content.ReadAsStringAsync(Ct);
        var logTable = WebUtility.HtmlDecode(details[details.IndexOf("id=\"device-logs\"", StringComparison.Ordinal)..]);
        logTable.IndexOf("bob@example.com", StringComparison.Ordinal)
            .ShouldBeInRange(0, logTable.IndexOf("alice@example.com", StringComparison.Ordinal)); // 新的在前
        logTable.ShouldContain("修改");

        (await PostFormAsync($"/Device/Delete/{id}", "alice@example.com", "主路由器")).StatusCode.ShouldBe(HttpStatusCode.Redirect);

        await using var db = PostgresFixture.CreateDbContext(_connectionString, TimeProvider.System);
        var logs = await db.DeviceLogs.OrderBy(l => l.Id).Select(l => new { l.Action, l.UserEmail }).ToListAsync(Ct);
        logs.Select(l => (l.Action, l.UserEmail)).ShouldBe(
        [
            (LogAction.Create, "alice@example.com"),
            (LogAction.Update, "bob@example.com"),
            (LogAction.Delete, "alice@example.com")
        ]);
    }

    /// <summary>
    /// 先開表單、再送出，兩次請求用不同的 token：IAP 的 token 只有 10 分鐘，使用者填表單時一定會換新，
    /// 防偽 token 綁定的是登入者（sub），不能因為換了 token 就失效。
    /// </summary>
    private async Task<HttpResponseMessage> PostFormAsync(string url, string email, string name)
    {
        var form = await SendAsync(HttpMethod.Get, url, email, issuedAt: DateTime.UtcNow.AddMinutes(-5));
        form.StatusCode.ShouldBe(HttpStatusCode.OK);
        var antiforgery = AntiforgeryTokenRegex().Match(await form.Content.ReadAsStringAsync(Ct));
        antiforgery.Success.ShouldBeTrue("表單頁沒有 antiforgery token");

        return await SendAsync(HttpMethod.Post, url, email, content: new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = name,
            ["Type"] = nameof(DeviceType.Router),
            ["RoomId"] = LivingRoom,
            ["Source"] = nameof(DeviceSource.Manual),
            ["__RequestVerificationToken"] = antiforgery.Groups[1].Value
        }));
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string email, DateTime? issuedAt = null, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add(IapAuthenticationExtensions.AssertionHeader, _iap.CreateToken(email: email, issuedAt: issuedAt));
        return await _client.SendAsync(request, Ct);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryTokenRegex();
}
