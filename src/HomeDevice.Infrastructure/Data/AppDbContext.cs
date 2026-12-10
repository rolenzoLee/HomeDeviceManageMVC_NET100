using HomeDevice.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HomeDevice.Infrastructure.Data;

public class AppDbContext : DbContext
{
    /// <summary>Device 的 shadow property：大寫正規化名稱，用於不分大小寫的唯一索引</summary>
    public const string NormalizedNameProperty = "NormalizedName";

    private readonly TimeProvider _timeProvider;

    public AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider timeProvider)
        : base(options)
    {
        _timeProvider = timeProvider;
    }

    public DbSet<Floor> Floors => Set<Floor>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<HaEntity> HaEntities => Set<HaEntity>();
    public DbSet<DeviceLog> DeviceLogs => Set<DeviceLog>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // DeviceLog → Device 是必要關聯，但 DeviceLog 刻意不套軟刪除篩選（要保留已刪除設備的紀錄）
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // 時間一律以 UTC 儲存；讀回時標記為 Utc，避免顯示時被當成本地時間
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditTimestamps();
        ApplyNormalizedNames();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditTimestamps();
        ApplyNormalizedNames();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    internal static string NormalizeName(string name) => name.Trim().ToUpperInvariant();

    private void ApplyNormalizedNames()
    {
        foreach (var entry in ChangeTracker.Entries<Device>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property<string>(NormalizedNameProperty).CurrentValue = NormalizeName(entry.Entity.Name);
            }
        }
    }

    private void ApplyAuditTimestamps()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // 只改了 HA 實體對應時，也要更新所屬設備的 UpdatedAt
        foreach (var entry in ChangeTracker.Entries<HaEntity>().ToList())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted &&
                entry.Entity.Device is { } owner &&
                Entry(owner).State == EntityState.Unchanged)
            {
                owner.UpdatedAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<ICreationAudited>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
    }

    private sealed class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableUtcDateTimeConverter()
            : base(
                v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v.Value : v.Value.ToUniversalTime()) : v,
                v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
        {
        }
    }

    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }
}
