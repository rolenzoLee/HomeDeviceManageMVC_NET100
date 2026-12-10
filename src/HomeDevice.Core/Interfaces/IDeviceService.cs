using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;

namespace HomeDevice.Core.Interfaces;

public interface IDeviceService
{
    /// <summary>依條件查詢設備；HA 來源的設備會以 HA 即時狀態呈現</summary>
    Task<IReadOnlyList<DeviceSummaryDto>> SearchAsync(DeviceQuery query, CancellationToken cancellationToken = default);

    Task<ServiceResult<DeviceDetailsDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoomOptionDto>> GetRoomOptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>新增設備，成功時 Value 為新設備 Id</summary>
    Task<ServiceResult<int>> CreateAsync(DeviceInput input, CancellationToken cancellationToken = default);

    Task<ServiceResult> UpdateAsync(int id, DeviceInput input, CancellationToken cancellationToken = default);

    /// <summary>軟刪除</summary>
    Task<ServiceResult> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
