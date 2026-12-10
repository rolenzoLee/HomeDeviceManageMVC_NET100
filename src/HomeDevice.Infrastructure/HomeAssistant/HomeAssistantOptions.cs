using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
namespace HomeDevice.Infrastructure.HomeAssistant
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
