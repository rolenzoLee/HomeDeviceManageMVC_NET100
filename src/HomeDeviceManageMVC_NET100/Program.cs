using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Options;
using HomeDevice.Core.Services;
using HomeDevice.Infrastructure;
using HomeDevice.Infrastructure.Data;
using HomeDevice.Infrastructure.Health;
using HomeDeviceManageMVC_NET100.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

// 基礎設施（資料庫、Repository、Home Assistant 用戶端）
builder.Services.AddInfrastructure(builder.Configuration);

// 商業邏輯
builder.Services.AddScoped<IDeviceService, DeviceService>();

// 功能開關
builder.Services.Configure<FeatureOptions>(builder.Configuration.GetSection(FeatureOptions.SectionName));

// 反向代理的 HTTPS 資訊與 cookie 的 Secure 屬性
builder.Services.AddWebSecurity();

// 登入身分：驗證 IAP 的簽章 token，預設所有頁面都要登入
builder.Services.AddIapAuthentication(builder.Configuration, builder.Environment);

var app = builder.Build();

// 最先執行，讓後面的中介軟體（HSTS、HTTPS 轉址、cookie）都看到正確的 HTTPS 狀態，錯誤頁也有安全標頭
if (!app.Environment.IsDevelopment())
{
    app.UseForwardedHeaders();
}

app.UseSecurityHeaders(app.Environment);

if (app.Environment.IsDevelopment())
{
    // 開發環境啟動時自動套用 Migration；正式環境請在部署流程中執行
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

// 健康檢查（Cloud Run 探測用）：
//   /healthz/live  存活：行程有回應即可，不檢查相依服務（避免資料庫短暫斷線時容器被一直重啟）
//   /healthz/ready 就緒：資料庫可連線（啟動探測用，連不上的新版本不會接到流量）
// 探測直接打容器，不會有 IAP 的 token，所以允許匿名
app.MapHealthChecks("/healthz/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/healthz/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(HealthCheckTags.Ready) }).AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

// 讓整合測試的 WebApplicationFactory<Program> 能參考到進入點
public partial class Program { }
