using System.Net;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using HomeDeviceManageMVC_NET100.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HomeDeviceManage.IntegrationTests.Security;

/// <summary>IAP token 的驗證規則。首頁不查資料庫，所以這裡不需要 PostgreSQL。</summary>
public sealed class IapAuthenticationTests : IAsyncLifetime
{
    private const string NoDatabase = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";

    private readonly TestIap _iap = new();
    private readonly DeviceAppFactory _factory = new(NoDatabase);
    private WebApplicationFactory<Program> _production = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _production = _iap.CreateHost(_factory, "Production", NoDatabase);
        _client = _production.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _production.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task ValidToken_IsAccepted()
    {
        (await GetStatusAsync("/", _iap.CreateToken())).ShouldBe(HttpStatusCode.OK);
    }

    public static TheoryData<string> InvalidTokenCases =>
    [
        "missing", "empty", "garbage", "wrong audience", "wrong issuer", "expired", "unknown key",
        "forged key with known kid", "tampered payload", "unsigned", "hmac with public key"
    ];

    [Theory]
    [MemberData(nameof(InvalidTokenCases))]
    public async Task InvalidToken_IsRejected(string name)
    {
        static SigningCredentials Es256(string kid) => new(TestIap.NewKey(kid), SecurityAlgorithms.EcdsaSha256);
        var valid = _iap.CreateToken();
        var token = name switch
        {
            "missing" => null,
            "empty" => string.Empty,
            "garbage" => "not-a-jwt",
            "wrong audience" => _iap.CreateToken(audience: "/projects/1/locations/asia-east1/services/other"),
            "wrong issuer" => _iap.CreateToken(issuer: "https://accounts.google.com"),
            "expired" => _iap.CreateToken(issuedAt: DateTime.UtcNow.AddMinutes(-11)),
            "unknown key" => _iap.CreateToken(credentials: Es256("other-key")),
            "forged key with known kid" => _iap.CreateToken(credentials: Es256(_iap.CurrentKey.KeyId)),
            "tampered payload" => ReplacePayload(valid, _iap.CreateToken(email: "attacker@example.com")),
            "unsigned" => _iap.CreateUnsignedToken(),
            "hmac with public key" => _iap.CreateHmacTokenSignedWithPublicKey(),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null)
        };

        (await GetStatusAsync("/", token)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/Device")]
    [InlineData("/Device/Create")]
    [InlineData("/Topology")]
    [InlineData("/css/site.css")]
    [InlineData("/no-such-page")]
    public async Task WithoutToken_EveryPageIsRejected(string path)
    {
        var response = await _client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues("X-Content-Type-Options").Single().ShouldBe("nosniff");
        response.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer"); // 不透露失敗原因
    }

    [Fact]
    public void OnlyHealthChecksAndErrorPage_AllowAnonymous()
    {
        // 之後新增的端點如果不小心開放匿名，這個測試會失敗
        var anonymous = _production.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action
                ? $"{action.ControllerName}/{action.ActionName}"
                : ((RouteEndpoint)e).RoutePattern.RawText)
            .Distinct();

        anonymous.ShouldBe(["/healthz/live", "/healthz/ready", "Home/Error"], ignoreOrder: true);
    }

    [Fact]
    public async Task HealthProbe_WorksWithoutToken()
    {
        (await GetStatusAsync("/healthz/live", token: null)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UnsignedIdentityHeaders_AreNotTrusted()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Goog-Authenticated-User-Email", $"accounts.google.com:{TestIap.UserEmail}");

        (await _client.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenInAuthorizationHeader_IsNotAccepted()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Authorization = new("Bearer", _iap.CreateToken());

        (await _client.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithoutEmail_IsForbidden()
    {
        // 沒有 Email 就無法記錄操作者
        (await GetStatusAsync("/", _iap.CreateToken(email: null))).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task KeyRotation_NewKeyIsPickedUpWithoutRestart()
    {
        (await GetStatusAsync("/", _iap.CreateToken())).ShouldBe(HttpStatusCode.OK);

        _iap.PublishNewKey("key-2");

        // 遇到沒看過的 kid 會觸發重新下載；下載在背景進行，所以允許短暫重試
        var status = HttpStatusCode.Unauthorized;
        for (var attempt = 0; attempt < 50 && status != HttpStatusCode.OK; attempt++)
        {
            status = await GetStatusAsync("/", _iap.CreateToken());
            await Task.Delay(50, Ct);
        }

        status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Staging_AcceptsOnlyItsOwnTokens()
    {
        // 直接使用 appsettings.Staging.json 的設定值
        await using var staging = _iap.CreateHost(_factory, "Staging", NoDatabase);
        using var client = staging.CreateClient();

        (await GetStatusAsync("/", _iap.CreateToken(TestIap.StagingAudience), client)).ShouldBe(HttpStatusCode.OK);
        (await GetStatusAsync("/", _iap.CreateToken(TestIap.ProductionAudience), client)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void MissingAudience_RefusesToStart()
    {
        using var misconfigured = _iap.CreateHost(_factory, "Production", NoDatabase)
            .WithWebHostBuilder(builder => builder.UseSetting("Iap:Audience", " "));

        Should.Throw<OptionsValidationException>(() => misconfigured.CreateClient())
            .Message.ShouldContain("Iap:Audience");
    }

    private async Task<HttpStatusCode> GetStatusAsync(string path, string? token, HttpClient? client = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Add(IapAuthenticationExtensions.AssertionHeader, token);
        }

        using var response = await (client ?? _client).SendAsync(request, Ct);
        return response.StatusCode;
    }

    /// <summary>保留原本的標頭與簽章，只換掉內容</summary>
    private static string ReplacePayload(string token, string other)
    {
        var parts = token.Split('.');
        return $"{parts[0]}.{other.Split('.')[1]}.{parts[2]}";
    }
}
