using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace HomeDeviceManageMVC_NET100.Security;

/// <summary>只在 Development 環境註冊：把所有請求視為固定的本機開發者。宣告名稱與 IAP token 相同。</summary>
internal sealed class DevelopmentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string SchemeName = "Development";
    internal const string Email = "developer@localhost";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(IapAuthenticationExtensions.SubjectClaim, "local-developer"),
                new Claim(IapAuthenticationExtensions.EmailClaim, Email)
            ],
            SchemeName, nameType: IapAuthenticationExtensions.EmailClaim, roleType: null);

        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
