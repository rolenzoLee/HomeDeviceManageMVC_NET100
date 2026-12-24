using HomeDevice.Core.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HomeDeviceManageMVC_NET100.Security;

/// <summary>
/// 登入由 Cloud Run 前面的 IAP 處理，網站再驗證 IAP 附上的簽章 JWT，確認請求真的經過 IAP、以及登入者是誰。
/// 規則見 https://cloud.google.com/iap/docs/signed-headers-howto
/// </summary>
public static class IapAuthenticationExtensions
{
    internal const string AssertionHeader = "X-Goog-IAP-JWT-Assertion";
    internal const string Issuer = "https://cloud.google.com/iap";
    internal const string PublicKeysUrl = "https://www.gstatic.com/iap/verify/public_key-jwk";

    // IAP token 內的原始宣告名稱
    internal const string EmailClaim = "email";
    internal const string SubjectClaim = "sub";

    public static IServiceCollection AddIapAuthentication(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

        if (environment.IsDevelopment())
        {
            // 本機沒有 IAP：以固定的開發者身分登入，讓同一套授權規則在本機也會執行
            services.AddAuthentication(DevelopmentAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, DevelopmentAuthenticationHandler>(
                    DevelopmentAuthenticationHandler.SchemeName, configureOptions: null);
        }
        else
        {
            AddIapJwt(services, configuration);
        }

        // 預設一律要登入；要公開的端點必須自己標示 AllowAnonymous，忘記標示時結果是擋下而不是放行
        var signedInUser = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(EmailClaim)
            .Build();
        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(signedInUser)
            .SetFallbackPolicy(signedInUser);

        return services;
    }

    private static void AddIapJwt(IServiceCollection services, IConfiguration configuration)
    {
        // 少了 Audience 就不啟動：Cloud Run 會繼續使用上一個正常的版本。
        // 檢查放在啟動時而不是這裡，因為 Migration bundle 也會執行到這段註冊程式，但它不需要登入設定。
        services.AddOptions<IapOptions>()
            .Bind(configuration.GetSection(IapOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), $"必須設定 {IapOptions.SectionName}:{nameof(IapOptions.Audience)}")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<IapOptions>>((options, iap) =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Issuer,
                    ValidAudience = iap.Value.Audience,
                    // 只接受 IAP 使用的演算法，不讓 token 自己決定要怎麼驗證
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = EmailClaim
                };
                options.MapInboundClaims = false; // 保留 sub、email 等原始名稱
                options.IncludeErrorDetails = false; // 失敗原因只寫進日誌，不告訴用戶端

                // 公鑰會輪替：由 ConfigurationManager 快取、定期更新，遇到沒看過的 kid 時也會重新下載
                options.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                    PublicKeysUrl,
                    new IapPublicKeysRetriever(),
                    new HttpDocumentRetriever(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }));

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = ReadIapHeader,
                    OnAuthenticationFailed = LogFailure
                };
            });
    }

    private static Task ReadIapHeader(MessageReceivedContext context)
    {
        var values = context.Request.Headers[AssertionHeader];
        if (values.Count == 1 && !string.IsNullOrEmpty(values[0]))
        {
            context.Token = values[0];
        }
        else
        {
            context.NoResult(); // 不退回去讀 Authorization 標頭
        }

        return Task.CompletedTask;
    }

    private static Task LogFailure(AuthenticationFailedContext context)
    {
        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(IapAuthenticationExtensions).FullName!)
            .LogWarning("IAP token 驗證失敗：{Reason}", context.Exception.Message);
        return Task.CompletedTask;
    }
}
