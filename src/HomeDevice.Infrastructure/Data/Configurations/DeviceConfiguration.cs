using HomeDevice.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeDevice.Infrastructure.Data.Configurations;

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("Devices");

        builder.Property(d => d.Name)
            .IsRequired()
            .HasMaxLength(Device.NameMaxLength);

        // 正規化名稱（大寫）是 shadow property：由 AppDbContext 在儲存時填入，用於不分大小寫的唯一性。
        // 不用 PostgreSQL 的 nondeterministic collation，因為那種定序不支援 LIKE / ILIKE 搜尋。
        builder.Property<string>(AppDbContext.NormalizedNameProperty)
            .IsRequired()
            .HasMaxLength(Device.NameMaxLength);

        // 列舉以字串儲存，資料庫可讀、調整列舉順序也不會讓舊資料錯位
        builder.Property(d => d.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(d => d.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.ConnectionStatus).HasConversion<string>().HasMaxLength(20);

        builder.Property(d => d.IpAddress).HasMaxLength(Device.IpAddressMaxLength);
        builder.Property(d => d.MacAddress).HasMaxLength(Device.MacAddressMaxLength);
        builder.Property(d => d.Brand).HasMaxLength(Device.BrandMaxLength);
        builder.Property(d => d.Model).HasMaxLength(Device.ModelMaxLength);
        builder.Property(d => d.Notes).HasMaxLength(Device.NotesMaxLength);
        builder.Property(d => d.UplinkPort).HasMaxLength(Device.UplinkPortMaxLength);
        builder.Property(d => d.LanIpAddress).HasMaxLength(Device.IpAddressMaxLength);
        builder.Property(d => d.DhcpRangeStart).HasMaxLength(Device.IpAddressMaxLength);
        builder.Property(d => d.DhcpRangeEnd).HasMaxLength(Device.IpAddressMaxLength);

        // 網路拓樸：自我參照的外鍵（設備 → 上游設備）。
        // Restrict：有下游的設備不能被實體刪除；軟刪除前由 DeviceService 檢查。
        builder.HasOne(d => d.ParentDevice)
            .WithMany()
            .HasForeignKey(d => d.ParentDeviceId)
            .OnDelete(DeleteBehavior.Restrict);

        // 軟刪除：一般查詢自動排除已刪除的設備
        builder.HasQueryFilter(d => !d.IsDeleted);

        // 同房間內未刪除的設備名稱唯一（部分索引）
        builder.HasIndex(nameof(Device.RoomId), AppDbContext.NormalizedNameProperty)
            .HasDatabaseName(DatabaseProviderConventions.DeviceNameInRoomIndex)
            .IsUnique()
            .HasFilter(DatabaseProviderConventions.ActiveDeviceIndexFilter);

        builder.HasMany(d => d.HaEntities)
            .WithOne(h => h.Device)
            .HasForeignKey(h => h.DeviceId)
            .OnDelete(DeleteBehavior.Cascade);

        // 有稽核紀錄的設備不可被實體刪除（本系統只做軟刪除）
        builder.HasMany(d => d.Logs)
            .WithOne(l => l.Device)
            .HasForeignKey(l => l.DeviceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
