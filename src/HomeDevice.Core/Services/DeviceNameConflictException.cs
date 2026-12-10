using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
namespace HomeDevice.Core.Services
{
    /// <summary>
    /// 同一房間內已有相同名稱的設備
    /// </summary>
    public class DeviceNameConflictException : Exception
    {
        public DeviceNameConflictException(string name, string? room)
            : base($"房間「{room ?? "(未指定)"}」已經有名為「{name}」的設備。")
        {
            Name = name;
            Room = room;
        }

        public string Name { get; }
        public string? Room { get; }
    }
}
