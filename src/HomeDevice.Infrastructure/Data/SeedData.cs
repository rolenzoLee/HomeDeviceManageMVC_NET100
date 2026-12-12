using HomeDevice.Core.Entities;

namespace HomeDevice.Infrastructure.Data;

/// <summary>初始資料：實際住家的樓層與房間（透過 Migration 的 HasData 寫入）</summary>
internal static class SeedData
{
    public static readonly Floor[] Floors =
    [
        new() { Id = 1, Name = "1F", SortOrder = 1 },
        new() { Id = 2, Name = "2F", SortOrder = 2 },
        new() { Id = 3, Name = "3F", SortOrder = 3 }
    ];

    public static readonly Room[] Rooms =
    [
        new() { Id = 1, FloorId = 1, Name = "客廳" },
        new() { Id = 2, FloorId = 2, Name = "書房" },
        new() { Id = 3, FloorId = 2, Name = "房間A" },
        new() { Id = 4, FloorId = 2, Name = "房間B" },
        new() { Id = 5, FloorId = 3, Name = "小客廳" },
        new() { Id = 6, FloorId = 3, Name = "房間A" },
        new() { Id = 7, FloorId = 3, Name = "房間B" },
        new() { Id = 8, FloorId = 3, Name = "房間C" },
        // 之後新增的房間：Id 接續往後編，不要改動既有 Id（已被設備參照）
        new() { Id = 9, FloorId = 2, Name = "房間C" }
    ];
}
