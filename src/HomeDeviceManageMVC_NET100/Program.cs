using HomeDevice.Infrastructure.HomeAssistant;
using HomeDevice.Infrastructure.Repositories;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// Home Assistant REST API（設定放在 appsettings 的 HomeAssistant 區段，Token 用 User Secrets）
builder.Services.Configure<HomeAssistantOptions>(
    builder.Configuration.GetSection(HomeAssistantOptions.SectionName));
builder.Services.AddHttpClient<IHomeAssistantClient, HomeAssistantClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// 設備服務。Repository 目前為記憶體實作，導入 EF Core 後替換。
builder.Services.AddSingleton<IDeviceRepository, InMemoryDeviceRepository>();
builder.Services.AddScoped<IDeviceService, DeviceService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

// 讓整合測試的 WebApplicationFactory<Program> 能參考到進入點
public partial class Program { }
