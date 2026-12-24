using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Interfaces;
using HomeDevice.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeDevice.Infrastructure.Repositories;

public sealed class DeviceRepository : IDeviceRepository
{
    private readonly AppDbContext _db;

    public DeviceRepository(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<Device>> SearchAsync(DeviceQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        IQueryable<Device> devices = _db.Devices
            .AsNoTracking()
            .Include(d => d.Room).ThenInclude(r => r.Floor)
            .Include(d => d.HaEntities);

        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            // ILIKE：PostgreSQL 不分大小寫的部分比對；使用者輸入的 % 與 _ 會被跳脫成一般字元
            var pattern = $"%{EscapeLikePattern(query.Name.Trim())}%";
            devices = devices.Where(d => EF.Functions.ILike(d.Name, pattern, DatabaseProviderConventions.LikeEscapeCharacter));
        }

        if (query.Type is { } type)
        {
            devices = devices.Where(d => d.Type == type);
        }

        if (query.Status is { } status)
        {
            devices = devices.Where(d => d.ConnectionStatus == status);
        }

        if (query.FloorId is { } floorId)
        {
            devices = devices.Where(d => d.Room.FloorId == floorId);
        }

        if (query.RoomId is { } roomId)
        {
            devices = devices.Where(d => d.RoomId == roomId);
        }

        return await devices
            .OrderBy(d => d.Room.Floor.SortOrder)
            .ThenBy(d => d.Room.Name)
            .ThenBy(d => d.Name)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    public Task<Device?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _db.Devices
            .Include(d => d.Room).ThenInclude(r => r.Floor)
            .Include(d => d.HaEntities)
            .Include(d => d.ParentDevice)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<int> CountChildrenAsync(int parentDeviceId, CancellationToken cancellationToken = default) =>
        _db.Devices.CountAsync(d => d.ParentDeviceId == parentDeviceId, cancellationToken);

    public Task<bool> NameExistsInRoomAsync(int roomId, string name, int? excludeId = null, CancellationToken cancellationToken = default) =>
        // 以正規化名稱（大寫）比對達成不分大小寫；全域篩選已排除軟刪除的設備
        _db.Devices.AnyAsync(
            d => d.RoomId == roomId &&
                 EF.Property<string>(d, AppDbContext.NormalizedNameProperty) == AppDbContext.NormalizeName(name) &&
                 (excludeId == null || d.Id != excludeId),
            cancellationToken);

    public async Task<IReadOnlyList<string>> GetEntityIdsInUseAsync(
        IReadOnlyCollection<string> entityIds,
        int? excludeDeviceId = null,
        CancellationToken cancellationToken = default)
    {
        if (entityIds.Count == 0)
        {
            return [];
        }

        return await _db.HaEntities
            .Where(h => entityIds.Contains(h.EntityId) && (excludeDeviceId == null || h.DeviceId != excludeDeviceId))
            .Select(h => h.EntityId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DeviceLog>> GetRecentLogsAsync(int deviceId, int count, CancellationToken cancellationToken = default) =>
        await _db.DeviceLogs
            .AsNoTracking()
            .Where(l => l.DeviceId == deviceId)
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Take(count)
            .ToListAsync(cancellationToken);

    public void Add(Device device) => _db.Devices.Add(device);

    public void AddLog(DeviceLog log) => _db.DeviceLogs.Add(log);

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DatabaseProviderConventions.IsUniqueViolation(ex, out var constraintName))
        {
            var constraint = constraintName switch
            {
                DatabaseProviderConventions.HaEntityIdIndex => UniqueConstraint.HaEntityId,
                DatabaseProviderConventions.DeviceNameInRoomIndex => UniqueConstraint.DeviceNameInRoom,
                _ => UniqueConstraint.Unknown
            };
            throw new UniqueConstraintException(constraint, ex);
        }
    }

    /// <summary>跳脫 LIKE 的萬用字元，讓使用者輸入的 % 與 _ 被當成一般字元</summary>
    internal static string EscapeLikePattern(string value) =>
        value
            .Replace(DatabaseProviderConventions.LikeEscapeCharacter, DatabaseProviderConventions.LikeEscapeCharacter + DatabaseProviderConventions.LikeEscapeCharacter)
            .Replace("%", DatabaseProviderConventions.LikeEscapeCharacter + "%")
            .Replace("_", DatabaseProviderConventions.LikeEscapeCharacter + "_");
}
