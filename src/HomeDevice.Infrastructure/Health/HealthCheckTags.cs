namespace HomeDevice.Infrastructure.Health;

/// <summary>健康檢查分組標籤</summary>
public static class HealthCheckTags
{
    /// <summary>就緒檢查：相依服務（資料庫）都可用才算就緒</summary>
    public const string Ready = "ready";
}
