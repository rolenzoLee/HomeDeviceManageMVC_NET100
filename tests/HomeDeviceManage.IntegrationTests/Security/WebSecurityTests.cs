using System.Net;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using HomeDeviceManageMVC_NET100.Security;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HomeDeviceManage.IntegrationTests.Security;

/// <summary>以 Production 環境啟動，驗證安全標頭與 Cloud Run 代理後方的 HTTPS 行為</summary>
[Collection(PostgresCollection.Name)]
public sealed class WebSecurityTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly TestIap _iap = new();
    private DeviceAppFactory _factory = null!;
    private WebApplicationFactory<Program> _production = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync(Ct);
        _factory = new DeviceAppFactory(connectionString);
        _production = _iap.CreateHost(_factory, "Production", connectionString);
        // 不用 localhost：HSTS 預設排除 localhost
        _client = _production.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://hdm.example"),
            AllowAutoRedirect = false
        });
        _client.DefaultRequestHeaders.Add(IapAuthenticationExtensions.AssertionHeader, _iap.CreateToken());
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _production.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Theory]
    [InlineData("/Device", HttpStatusCode.OK)]
    [InlineData("/Device/Create", HttpStatusCode.OK)]
    [InlineData("/Topology", HttpStatusCode.OK)]
    [InlineData("/Device/Details/999999", HttpStatusCode.NotFound)]
    [InlineData("/css/site.css", HttpStatusCode.OK)]
    public async Task Response_AlwaysHasSecurityHeaders(string path, HttpStatusCode expectedStatus)
    {
        var response = await _client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(expectedStatus);
        ShouldHaveSecurityHeaders(response);
    }

    [Fact]
    public async Task UnhandledException_ErrorPageHasSecurityHeaders()
    {
        // PostgreSQL 不接受 NUL 字元，藉此觸發未處理的例外
        var response = await _client.GetAsync("/Device?Name=%00", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        ShouldHaveSecurityHeaders(response);
    }

    [Fact]
    public async Task Pages_HaveNoInlineScriptsBlockedByCsp()
    {
        foreach (var path in new[] { "/", "/Device", "/Device/Create", "/Topology" })
        {
            var html = await _client.GetStringAsync(path, Ct);

            html.ShouldNotMatch(@"<script(?![^>]*\ssrc=)[^>]*>");
            html.ShouldNotMatch(@"<style|\sstyle=|\son[a-z]+=""");
        }
    }

    [Fact]
    public async Task ForwardedHttps_SetsSecureCookieAndHsts()
    {
        var response = await GetCreateFormAsync(forwardedProto: "https");

        response.Headers.GetValues("Set-Cookie")
            .Single(c => c.Contains("Antiforgery")).ShouldContain("secure", Case.Insensitive);
        response.Headers.Contains("Strict-Transport-Security").ShouldBeTrue();
    }

    [Fact]
    public async Task PlainHttp_DoesNotSetSecureCookie()
    {
        // Cloud Run 的健康探測與本機開發都是 HTTP，不能因此失敗
        var response = await GetCreateFormAsync(forwardedProto: null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Set-Cookie")
            .Single(c => c.Contains("Antiforgery")).ShouldNotContain("secure", Case.Insensitive);
    }

    private async Task<HttpResponseMessage> GetCreateFormAsync(string? forwardedProto)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Device/Create");
        if (forwardedProto is not null)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
        }

        return await _client.SendAsync(request, Ct);
    }

    private static void ShouldHaveSecurityHeaders(HttpResponseMessage response)
    {
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'self'");
        response.Headers.GetValues("X-Content-Type-Options").Single().ShouldBe("nosniff");
        response.Headers.GetValues("X-Frame-Options").Single().ShouldBe("DENY");
        response.Headers.GetValues("Referrer-Policy").Single().ShouldBe("same-origin");
    }
}
