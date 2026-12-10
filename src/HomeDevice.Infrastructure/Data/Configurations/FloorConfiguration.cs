using HomeDevice.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeDevice.Infrastructure.Data.Configurations;

internal sealed class FloorConfiguration : IEntityTypeConfiguration<Floor>
{
    public void Configure(EntityTypeBuilder<Floor> builder)
    {
        builder.ToTable("Floors");
        builder.Property(f => f.Name).IsRequired().HasMaxLength(Floor.NameMaxLength);
        builder.HasIndex(f => f.Name).IsUnique();

        builder.HasMany(f => f.Rooms)
            .WithOne(r => r.Floor)
            .HasForeignKey(r => r.FloorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(SeedData.Floors);
    }
}
