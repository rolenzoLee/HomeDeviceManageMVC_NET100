using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Dtos;

public record DeviceDetailsDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DeviceType Type { get; init; }
    public int FloorId { get; init; }
    public string FloorName { get; init; } = string.Empty;
    public int RoomId { get; init; }
    public string RoomName { get; init; } = string.Empty;
    public DeviceSource Source { get; init; }
    public string? IpAddress { get; init; }
    public string? MacAddress { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public string? Notes { get; init; }
    public int? ParentDeviceId { get; init; }
    public string? ParentDeviceName { get; init; }
    public string? UplinkPort { get; init; }

    /// <summary>預設閘道：由上游設備的 LAN IP 推得，不另外儲存</summary>
    public string? DefaultGateway { get; init; }

    /// <summary>設備 IP 不在上游設備的 LAN 網段內（可能是資料填錯或接線不符）</summary>
    public bool IpOutsideUplinkSubnet { get; init; }

    public string? LanIpAddress { get; init; }
    public int? LanPrefixLength { get; init; }
    public string? DhcpRangeStart { get; init; }
    public string? DhcpRangeEnd { get; init; }
    public ConnectionStatus Status { get; init; }
    public DateTime? LastSeenAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    public IReadOnlyList<HaEntityDto> HaEntities { get; init; } = [];

    /// <summary>最近的異動紀錄，新的在前</summary>
    public IReadOnlyList<DeviceLogDto> RecentLogs { get; init; } = [];
}

public record HaEntityDto(string EntityId, HaEntityRole Role);

/// <param name="UserEmail">操作者；加入登入驗證之前的紀錄為 null</param>
public record DeviceLogDto(LogAction Action, string? UserEmail, DateTime CreatedAt);
