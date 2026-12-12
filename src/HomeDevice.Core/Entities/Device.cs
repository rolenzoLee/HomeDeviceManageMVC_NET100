using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Entities;

/// <summary>設備。軟刪除：IsDeleted = true 的資料不會出現在一般查詢中（全域查詢篩選）。</summary>
public class Device : IAuditable
{
    public const int NameMaxLength = 50;
    public const int IpAddressMaxLength = 45; // IPv6 最長字串
    public const int MacAddressMaxLength = 17; // AA:BB:CC:DD:EE:FF
    public const int BrandMaxLength = 50;
    public const int ModelMaxLength = 50;
    public const int NotesMaxLength = 200;
    public const int UplinkPortMaxLength = 20;

    public int Id { get; set; }

    /// <summary>設備名稱（同一房間內唯一，不分大小寫）</summary>
    public string Name { get; set; } = string.Empty;

    public DeviceType Type { get; set; }

    public int RoomId { get; set; }

    public Room Room { get; set; } = null!;

    public DeviceSource Source { get; set; }

    public string? IpAddress { get; set; }

    public string? MacAddress { get; set; }

    public string? Brand { get; set; }

    public string? Model { get; set; }

    public string? Notes { get; set; }

    // ---------- 網路拓樸 ----------
    // 每台設備指向自己的上游（接在哪台路由器 / 數據機的哪個埠），沒有上游的就是樹根。
    // 預設閘道不另外存：它就是上游設備的 LAN IP，存兩份遲早會不一致。

    /// <summary>上游設備（接在哪一台）</summary>
    public int? ParentDeviceId { get; set; }

    public Device? ParentDevice { get; set; }

    /// <summary>接在上游設備的哪個埠，例如 "2" 或 "LAN 3"</summary>
    public string? UplinkPort { get; set; }

    /// <summary>LAN 端 IP（只有路由器 / 數據機有，同時是下游設備的預設閘道）</summary>
    public string? LanIpAddress { get; set; }

    /// <summary>LAN 網段的 CIDR 前綴長度，例如 24 = 255.255.255.0</summary>
    public int? LanPrefixLength { get; set; }

    public string? DhcpRangeStart { get; set; }

    public string? DhcpRangeEnd { get; set; }

    /// <summary>最後已知的連線狀態</summary>
    public ConnectionStatus ConnectionStatus { get; set; } = ConnectionStatus.Unknown;

    /// <summary>最後一次確認在線的時間（UTC）</summary>
    public DateTime? LastSeenAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public bool IsDeleted { get; set; }

    /// <summary>對應的 Home Assistant 實體</summary>
    public List<HaEntity> HaEntities { get; set; } = new();

    public ICollection<DeviceLog> Logs { get; set; } = new List<DeviceLog>();
}
