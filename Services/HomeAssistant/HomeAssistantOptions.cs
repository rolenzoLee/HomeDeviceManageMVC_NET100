namespace HomeDeviceManageMVC_NET100.Services.HomeAssistant
{
    /// <summary>
    /// Home Assistant 連線設定。AccessToken 請放在 User Secrets 或環境變數，不要提交到版控。
    /// </summary>
    public class HomeAssistantOptions
    {
        public const string SectionName = "HomeAssistant";

        /// <summary>例如 http://homeassistant.local:8123/</summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>HA Long-Lived Access Token</summary>
        public string AccessToken { get; set; } = string.Empty;
    }
}
