using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Interfaces;

namespace HomeDeviceManage.UnitTests.TestDoubles;

/// <summary>
/// 以記憶體模擬 IDeviceRepository，行為對齊 EF 實作：查不到已軟刪除的設備、
/// 名稱比對不分大小寫、Add/AddLog 要到 SaveChangesAsync 才生效。
/// </summary>
public sealed class FakeDeviceRepository : IDeviceRepository
{
    private readonly FakeRoomRepository _rooms;
    private readonly List<Device> _pendingDevices = [];
    private readonly List<DeviceLog> _pendingLogs = [];
    private int _nextId;

    public FakeDeviceRepository(FakeRoomRepository rooms)
    {
        _rooms = rooms;
    }

    /// <summary>所有設備（含已軟刪除），供斷言用</summary>
    public List<Device> Devices { get; } = [];

    /// <summary>已儲存的稽核紀錄</summary>
    public List<DeviceLog> Logs { get; } = [];

    public int SaveCount { get; private set; }

    /// <summary>設定後，下一次 SaveChangesAsync 會丟出這個例外（模擬資料庫唯一索引衝突）</summary>
    public Exception? ThrowOnNextSave { get; set; }

    public Task<IReadOnlyList<Device>> SearchAsync(DeviceQuery query, CancellationToken cancellationToken = default)
    {
        IEnumerable<Device> result = Active();

        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            result = result.Where(d => d.Name.Contains(query.Name, StringComparison.OrdinalIgnoreCase));
        }

        if (query.Type is { } type)
        {
            result = result.Where(d => d.Type == type);
        }

        if (query.Status is { } status)
        {
            result = result.Where(d => d.ConnectionStatus == status);
        }

        if (query.FloorId is { } floorId)
        {
            result = result.Where(d => d.Room.FloorId == floorId);
        }

        if (query.RoomId is { } roomId)
        {
            result = result.Where(d => d.RoomId == roomId);
        }

        IReadOnlyList<Device> list = result
            .OrderBy(d => d.Room.Floor.SortOrder)
            .ThenBy(d => d.Room.Name)
            .ThenBy(d => d.Name)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<Device?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var device = Active().FirstOrDefault(d => d.Id == id);
        if (device is not null)
        {
            // 對齊 EF 的 Include(ParentDevice)：已刪除的上游查不到
            device.ParentDevice = Active().FirstOrDefault(d => d.Id == device.ParentDeviceId);
        }

        return Task.FromResult(device);
    }

    public Task<int> CountChildrenAsync(int parentDeviceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Active().Count(d => d.ParentDeviceId == parentDeviceId));

    public Task<bool> NameExistsInRoomAsync(int roomId, string name, int? excludeId = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(Active().Any(d =>
            d.RoomId == roomId &&
            string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase) &&
            d.Id != excludeId));

    public Task<IReadOnlyList<string>> GetEntityIdsInUseAsync(
        IReadOnlyCollection<string> entityIds,
        int? excludeDeviceId = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> inUse = Active()
            .Where(d => d.Id != excludeDeviceId)
            .SelectMany(d => d.HaEntities)
            .Select(h => h.EntityId)
            .Where(entityIds.Contains)
            .ToList();
        return Task.FromResult(inUse);
    }

    public Task<IReadOnlyList<DeviceLog>> GetRecentLogsAsync(int deviceId, int count, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DeviceLog> logs = Logs.Where(l => l.DeviceId == deviceId).Reverse().Take(count).ToList();
        return Task.FromResult(logs);
    }

    public void Add(Device device) => _pendingDevices.Add(device);

    public void AddLog(DeviceLog log) => _pendingLogs.Add(log);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (ThrowOnNextSave is { } exception)
        {
            ThrowOnNextSave = null;
            _pendingDevices.Clear();
            _pendingLogs.Clear();
            throw exception;
        }

        foreach (var device in _pendingDevices)
        {
            device.Id = ++_nextId;
            device.Room = _rooms.Find(device.RoomId);
            Devices.Add(device);
        }

        // 編輯時可能換房間，同步導覽屬性
        foreach (var device in Devices)
        {
            device.Room = _rooms.Find(device.RoomId);
        }

        foreach (var log in _pendingLogs)
        {
            log.DeviceId = log.Device.Id;
            Logs.Add(log);
        }

        _pendingDevices.Clear();
        _pendingLogs.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }

    private IEnumerable<Device> Active() => Devices.Where(d => !d.IsDeleted);
}
