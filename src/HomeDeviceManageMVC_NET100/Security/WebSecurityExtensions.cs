using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace HomeDeviceManageMVC_NET100.Security;

/// <summary>網站層的安全設定：代理轉送的 HTTPS 資訊、cookie 與回應標頭</summary>
public static class WebSecurityExtensions
{
    // 只允許載入本站的資源。data: 是 Bootstrap 的圖示（以 data URI 內嵌在 CSS 中）需要的。
    internal const string ContentSecurityPolicy =
        "default-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static IServiceCollection AddWebSecurity(this IServiceCollection services)
    {
        // Cloud Run 在前端終止 TLS，再以 HTTP 轉給容器，原始協定放在 X-Forwarded-Proto。
        // 容器只能經由 Cloud Run 連到，代理的 IP 也不固定，所以不限制代理來源；只採用協定，不採用用戶端 IP 與主機名稱。
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        // HTTPS 時 cookie 帶 Secure；本機用 HTTP 開發時仍可運作
        services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
        services.Configure<CookieTempDataProviderOptions>(options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);

        return services;
    }

    /// <summary>
    /// 為所有回應加上安全標頭。開發環境的 CSP 只回報不阻擋，避免擋住 Visual Studio 注入的熱重載腳本。
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, IHostEnvironment environment)
    {
        var cspHeader = environment.IsDevelopment() ? "Content-Security-Policy-Report-Only" : "Content-Security-Policy";

        return app.Use((context, next) =>
        {
            // 在送出前才設定：例外處理會清空已設定的標頭，這樣錯誤頁也會帶到
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers[cspHeader] = ContentSecurityPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "same-origin";
                return Task.CompletedTask;
            });

            return next(context);
        });
    }
}
