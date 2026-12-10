using HomeDevice.Core.Entities;
using HomeDevice.Core.Interfaces;
using HomeDevice.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeDevice.Infrastructure.Repositories;

public sealed class RoomRepository : IRoomRepository
{
    private readonly AppDbContext _db;

    public RoomRepository(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<Room>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await _db.Rooms
            .AsNoTracking()
            .Include(r => r.Floor)
            .OrderBy(r => r.Floor.SortOrder)
            .ThenBy(r => r.Name)
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default) =>
        _db.Rooms.AnyAsync(r => r.Id == id, cancellationToken);
}
