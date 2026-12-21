using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Dtos;

/// <summary>網路拓樸：以「上游設備」關係組成的樹</summary>
public record NetworkTopologyDto
{
    /// <summary>樹根：沒有上游的網路設備（通常是數據機），或已有設備接在它下面的設備</summary>
    public IReadOnlyList<TopologyNodeDto> Roots { get; init; } = [];

    /// <summary>尚未設定上游、也沒有下游的一般設備（不放進樹裡，避免樹根一長串）</summary>
    public IReadOnlyList<TopologyNodeDto> Unlinked { get; init; } = [];

    public int DeviceCount { get; init; }

    public int OnlineCount { get; init; }
}

/// <summary>拓樸樹的一個節點</summary>
public record TopologyNodeDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DeviceType Type { get; init; }
    public string FloorName { get; init; } = string.Empty;
    public string RoomName { get; init; } = string.Empty;
    public ConnectionStatus Status { get; init; }
    public string? IpAddress { get; init; }

    /// <summary>路由器 / 數據機的 LAN IP（也是下游的預設閘道）</summary>
    public string? LanIpAddress { get; init; }

    public int? LanPrefixLength { get; init; }

    /// <summary>接在上游設備的哪個埠</summary>
    public string? UplinkPort { get; init; }

    /// <summary>直接接在這台下面的設備，依埠號、名稱排序</summary>
    public IReadOnlyList<TopologyNodeDto> Children { get; init; } = [];

    /// <summary>所有下游設備數（含間接）</summary>
    public int DescendantCount => Children.Sum(c => 1 + c.DescendantCount);
}
