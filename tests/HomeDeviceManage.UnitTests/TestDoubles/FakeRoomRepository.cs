using HomeDevice.Core.Entities;
using HomeDevice.Core.Interfaces;

namespace HomeDeviceManage.UnitTests.TestDoubles;

/// <summary>固定的樓層 / 房間資料（與正式 Seed 相同的結構）</summary>
public sealed class FakeRoomRepository : IRoomRepository
{
    public static readonly Floor Floor1 = new() { Id = 1, Name = "1F", SortOrder = 1 };
    public static readonly Floor Floor2 = new() { Id = 2, Name = "2F", SortOrder = 2 };

    public const int LivingRoomId = 1;
    public const int StudyId = 2;
    public const int BedroomId = 3;

    private readonly List<Room> _rooms =
    [
        new() { Id = LivingRoomId, FloorId = 1, Floor = Floor1, Name = "客廳" },
        new() { Id = StudyId, FloorId = 2, Floor = Floor2, Name = "書房" },
        new() { Id = BedroomId, FloorId = 2, Floor = Floor2, Name = "房間A" }
    ];

    public Room Find(int id) => _rooms.Single(r => r.Id == id);

    public Task<IReadOnlyList<Room>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Room> rooms = _rooms.OrderBy(r => r.Floor.SortOrder).ThenBy(r => r.Name).ToList();
        return Task.FromResult(rooms);
    }

    public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_rooms.Any(r => r.Id == id));
}
