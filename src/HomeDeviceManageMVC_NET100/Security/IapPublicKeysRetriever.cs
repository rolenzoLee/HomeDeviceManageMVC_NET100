using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HomeDeviceManageMVC_NET100.Security;

/// <summary>
/// IAP 只提供公鑰清單（JWKS），沒有標準的 OpenID Connect 探索文件，
/// 所以自己把公鑰清單轉成 JwtBearer 認得的設定物件。
/// </summary>
internal sealed class IapPublicKeysRetriever : IConfigurationRetriever<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        string address, IDocumentRetriever retriever, CancellationToken cancel)
    {
        var keys = new JsonWebKeySet(await retriever.GetDocumentAsync(address, cancel));

        var configuration = new OpenIdConnectConfiguration { Issuer = IapAuthenticationExtensions.Issuer };
        foreach (var key in keys.GetSigningKeys())
        {
            configuration.SigningKeys.Add(key);
        }

        return configuration;
    }
}
