using HomeDevice.Core.Interfaces;

namespace HomeDeviceManageMVC_NET100.Security;

/// <summary>從已通過驗證的登入身分取得操作者，不直接讀請求標頭</summary>
internal sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? Email => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
        ? user.FindFirst(IapAuthenticationExtensions.EmailClaim)?.Value
        : null;
}
