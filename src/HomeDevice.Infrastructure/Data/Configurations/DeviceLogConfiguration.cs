using HomeDevice.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeDevice.Infrastructure.Data.Configurations;

internal sealed class DeviceLogConfiguration : IEntityTypeConfiguration<DeviceLog>
{
    public void Configure(EntityTypeBuilder<DeviceLog> builder)
    {
        builder.ToTable("DeviceLogs");
        builder.Property(l => l.Action).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(l => new { l.DeviceId, l.CreatedAt });

        // 刻意不加軟刪除篩選：已刪除設備的稽核紀錄仍要能查詢
    }
}
