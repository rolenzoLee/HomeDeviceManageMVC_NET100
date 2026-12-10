using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Dtos;

/// <summary>設備查詢條件，所有條件皆為選填，以 AND 組合</summary>
public class DeviceQuery
{
    /// <summary>名稱部分比對（不分大小寫）</summary>
    public string? Name { get; set; }

    public DeviceType? Type { get; set; }

    public ConnectionStatus? Status { get; set; }

    public int? FloorId { get; set; }

    public int? RoomId { get; set; }

    public bool HasAnyFilter =>
        !string.IsNullOrWhiteSpace(Name) || Type.HasValue || Status.HasValue || FloorId.HasValue || RoomId.HasValue;
}
