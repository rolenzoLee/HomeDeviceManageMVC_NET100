using HomeDevice.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeDevice.Infrastructure.Data.Configurations;

internal sealed class HaEntityConfiguration : IEntityTypeConfiguration<HaEntity>
{
    public void Configure(EntityTypeBuilder<HaEntity> builder)
    {
        builder.ToTable("HaEntities");
        builder.Property(h => h.EntityId).IsRequired().HasMaxLength(HaEntity.EntityIdMaxLength);
        builder.HasIndex(h => h.EntityId)
            .HasDatabaseName(DatabaseProviderConventions.HaEntityIdIndex)
            .IsUnique();
        builder.Property(h => h.Role).HasConversion<string>().HasMaxLength(20);

        // 與 Device 的軟刪除篩選一致
        builder.HasQueryFilter(h => !h.Device.IsDeleted);
    }
}
