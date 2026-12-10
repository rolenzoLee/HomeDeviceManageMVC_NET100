using HomeDevice.Core.Entities;

namespace HomeDevice.Core.Interfaces;

public interface IRoomRepository
{
    /// <summary>所有房間（含樓層），依樓層排序、房間名稱排序</summary>
    Task<IReadOnlyList<Room>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default);
}
