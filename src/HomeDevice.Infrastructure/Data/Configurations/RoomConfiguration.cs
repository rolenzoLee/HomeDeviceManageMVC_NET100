using HomeDevice.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeDevice.Infrastructure.Data.Configurations;

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("Rooms");
        builder.Property(r => r.Name).IsRequired().HasMaxLength(Room.NameMaxLength);

        // 不同樓層可以有同名房間（2F 與 3F 都有房間A），同一樓層內唯一
        builder.HasIndex(r => new { r.FloorId, r.Name }).IsUnique();

        // 房間底下還有設備時不可刪除房間
        builder.HasMany(r => r.Devices)
            .WithOne(d => d.Room)
            .HasForeignKey(d => d.RoomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(SeedData.Rooms);
    }
}
