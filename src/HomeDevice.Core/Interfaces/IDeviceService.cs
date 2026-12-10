using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;

namespace HomeDevice.Core.Interfaces
{
    public interface IDeviceService
    {
        /// <summary>依條件查詢設備，並從 HA 取得即時連線狀態</summary>
        Task<IReadOnlyList<DeviceViewModel>> SearchAsync(DeviceSearchRequest request, CancellationToken cancellationToken = default);

        /// <summary>新增設備</summary>
        /// <exception cref="DeviceNameConflictException">同一房間已有同名設備</exception>
        Task<DeviceViewModel> CreateAsync(CreateDeviceRequest request, CancellationToken cancellationToken = default);

        /// <summary>軟刪除設備，找不到時回傳 false</summary>
        Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
    }
}
