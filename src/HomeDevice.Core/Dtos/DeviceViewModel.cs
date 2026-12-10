using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
namespace HomeDevice.Core.Dtos
{
    public class DeviceViewModel
    {
        /// <summary>
        /// 裝置ID
        /// </summary>
        public int DeviceId { get; set; }
        /// <summary>
        /// 裝置名稱
        /// </summary>
        public string? DeviceName { get; set; }
        /// <summary>
        /// 裝置類型（原 Mode 欄位已依需求規格併入類型）
        /// </summary>
        public string? Type { get; set; }
        /// <summary>
        /// 連線狀態
        /// </summary>
        public DeviceStatus Status { get; set; }
        /// <summary>
        /// 樓層
        /// </summary>
        public string? Floor { get; set; }
        /// <summary>
        /// 房間
        /// </summary>
        public string? Room { get; set; }
    }
}
