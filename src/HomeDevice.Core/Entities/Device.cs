using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Entities;

/// <summary>設備。軟刪除：IsDeleted = true 的資料不會出現在一般查詢中（全域查詢篩選）。</summary>
public class Device : IAuditable
{
    public const int NameMaxLength = 50;
    public const int IpAddressMaxLength = 45; // IPv6 最長字串
    public const int MacAddressMaxLength = 17; // AA:BB:CC:DD:EE:FF

    public int Id { get; set; }

    /// <summary>設備名稱（同一房間內唯一，不分大小寫）</summary>
    public string Name { get; set; } = string.Empty;

    public DeviceType Type { get; set; }

    public int RoomId { get; set; }

    public Room Room { get; set; } = null!;

    public DeviceSource Source { get; set; }

    public string? IpAddress { get; set; }

    public string? MacAddress { get; set; }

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
