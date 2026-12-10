using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Dtos;

/// <summary>設備清單的一列</summary>
public record DeviceSummaryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DeviceType Type { get; init; }
    public string FloorName { get; init; } = string.Empty;
    public string RoomName { get; init; } = string.Empty;
    public DeviceSource Source { get; init; }

    /// <summary>有效狀態：HA 設備取 HA 即時狀態，HA 無法連線或手動設備取資料庫最後狀態</summary>
    public ConnectionStatus Status { get; init; }

    public DateTime? LastSeenAt { get; init; }
}
