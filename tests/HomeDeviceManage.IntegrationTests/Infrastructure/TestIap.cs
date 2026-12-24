using System.Security.Cryptography;
using System.Text;
using HomeDeviceManageMVC_NET100.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HomeDeviceManage.IntegrationTests.Infrastructure;

/// <summary>
/// 模擬 IAP：用測試金鑰簽發 token，並以 Google 公鑰清單的格式（JWKS）提供公鑰。
/// 網站端的驗證程式完全不替換，只把「下載公鑰」這一步改成讀這裡的公鑰。
/// </summary>
public sealed class TestIap : IDocumentRetriever
{
    public const string UserEmail = "owner@example.com";
    public const string StagingAudience = "/projects/316563436675/locations/asia-east1/services/hdm-staging";
    public const string ProductionAudience = "/projects/316563436675/locations/asia-east1/services/hdm-prod";

    private readonly List<ECDsaSecurityKey> _published = [];

    public TestIap() => CurrentKey = PublishNewKey("key-1");

    public ECDsaSecurityKey CurrentKey { get; private set; }

    public static ECDsaSecurityKey NewKey(string kid) => new(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = kid };

    /// <summary>模擬金鑰輪替：新金鑰加入公鑰清單，之後改用它簽章</summary>
    public ECDsaSecurityKey PublishNewKey(string kid)
    {
        CurrentKey = NewKey(kid);
        _published.Add(CurrentKey);
        return CurrentKey;
    }

    /// <summary>簽發一張 IAP token；不指定參數時就是 prod 會接受的有效 token</summary>
    public string CreateToken(
        string audience = ProductionAudience,
        string issuer = "https://cloud.google.com/iap",
        string? email = UserEmail,
        DateTime? issuedAt = null,
        SigningCredentials? credentials = null)
    {
        var issued = issuedAt ?? DateTime.UtcNow;
        var claims = new Dictionary<string, object> { ["sub"] = "accounts.google.com:1234567890" };
        if (email is not null)
        {
            claims["email"] = email;
        }

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = issued,
            Expires = issued.AddMinutes(10),
            SigningCredentials = credentials ?? new SigningCredentials(CurrentKey, SecurityAlgorithms.EcdsaSha256)
        });
    }

    /// <summary>公鑰清單，格式與 https://www.gstatic.com/iap/verify/public_key-jwk 相同</summary>
    public string PublicKeysJson()
    {
        var keys = _published.Select(key =>
        {
            var point = key.ECDsa.ExportParameters(includePrivateParameters: false).Q;
            return $$"""{"alg":"ES256","crv":"P-256","kid":"{{key.KeyId}}","kty":"EC","use":"sig","x":"{{Base64UrlEncoder.Encode(point.X)}}","y":"{{Base64UrlEncoder.Encode(point.Y)}}"}""";
        });
        return $$"""{"keys":[{{string.Join(',', keys)}}]}""";
    }

    Task<string> IDocumentRetriever.GetDocumentAsync(string address, CancellationToken cancel)
    {
        address.ShouldBe("https://www.gstatic.com/iap/verify/public_key-jwk");
        return Task.FromResult(PublicKeysJson());
    }

    /// <summary>未簽章的 token（alg: none），內容與有效 token 相同</summary>
    public string CreateUnsignedToken()
    {
        var payload = CreateToken().Split('.')[1];
        return $"{Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""")}.{payload}.";
    }

    /// <summary>演算法混淆攻擊：把公開的公鑰當成 HMAC 密鑰來簽章</summary>
    public string CreateHmacTokenSignedWithPublicKey()
    {
        var publicKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(CurrentKey.ECDsa.ExportSubjectPublicKeyInfoPem()))
        {
            KeyId = CurrentKey.KeyId
        };
        return CreateToken(credentials: new SigningCredentials(publicKey, SecurityAlgorithms.HmacSha256));
    }

    /// <summary>以指定環境（非 Development）啟動網站，公鑰改由這個物件提供</summary>
    public WebApplicationFactory<Program> CreateHost(DeviceAppFactory factory, string environment, string connectionString) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.ConfigureTestServices(services =>
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                    options.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                        IapAuthenticationExtensions.PublicKeysUrl, new IapPublicKeysRetriever(), this)));
        });
}
