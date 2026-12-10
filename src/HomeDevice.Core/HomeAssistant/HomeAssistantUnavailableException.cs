using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
namespace HomeDevice.Core.HomeAssistant
{
    /// <summary>
    /// 無法連線到 Home Assistant，或 HA 回傳非預期的錯誤
    /// </summary>
    public class HomeAssistantUnavailableException : Exception
    {
        public HomeAssistantUnavailableException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }
}
