namespace HomeDeviceManageMVC_NET100.Security;

/// <summary>IAP（Identity-Aware Proxy）驗證設定。不是機密，各環境的值放在 appsettings.{環境}.json。</summary>
public sealed class IapOptions
{
    public const string SectionName = "Iap";

    /// <summary>
    /// JWT 的 aud：這張 token 是發給哪一個服務的。Cloud Run 的格式為
    /// /projects/{專案編號}/locations/{區域}/services/{服務名稱}
    /// </summary>
    public string Audience { get; set; } = string.Empty;
}
