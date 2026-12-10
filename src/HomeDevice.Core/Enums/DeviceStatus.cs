using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
namespace HomeDevice.Core.Enums
{
    /// <summary>
    /// 設備連線狀態（由 Home Assistant 實體狀態推導）
    /// </summary>
    public enum DeviceStatus
    {
        Unknown = 0,
        Online = 1,
        Offline = 2
    }
}
