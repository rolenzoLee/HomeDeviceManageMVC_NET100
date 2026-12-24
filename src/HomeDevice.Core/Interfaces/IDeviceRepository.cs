using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;

namespace HomeDevice.Core.Interfaces;

/// <summary>設備資料存取。已軟刪除的設備一律查不到。</summary>
public interface IDeviceRepository
{
    /// <summary>依條件查詢（唯讀、不追蹤），含 Room.Floor 與 HaEntities，依樓層排序、房間名稱、設備名稱排序</summary>
    Task<IReadOnlyList<Device>> SearchAsync(DeviceQuery query, CancellationToken cancellationToken = default);

    /// <summary>取得單一設備（會追蹤變更），含 Room.Floor、HaEntities 與上游設備</summary>
    Task<Device?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>同房間是否已有同名設備（不分大小寫），excludeId 用於編輯時排除自己</summary>
    Task<bool> NameExistsInRoomAsync(int roomId, string name, int? excludeId = null, CancellationToken cancellationToken = default);

    /// <summary>回傳 entityIds 中已被其他設備使用的 entity_id</summary>
    Task<IReadOnlyList<string>> GetEntityIdsInUseAsync(IReadOnlyCollection<string> entityIds, int? excludeDeviceId = null, CancellationToken cancellationToken = default);

    /// <summary>直接接在這台設備下游、且未刪除的設備數</summary>
    Task<int> CountChildrenAsync(int parentDeviceId, CancellationToken cancellationToken = default);

    /// <summary>設備最近的異動紀錄（唯讀），新的在前</summary>
    Task<IReadOnlyList<DeviceLog>> GetRecentLogsAsync(int deviceId, int count, CancellationToken cancellationToken = default);

    void Add(Device device);

    void AddLog(DeviceLog log);

    /// <exception cref="Common.UniqueConstraintException">違反唯一索引</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
