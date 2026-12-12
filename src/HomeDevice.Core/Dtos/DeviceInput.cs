using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Dtos;

/// <summary>新增 / 編輯設備的輸入資料</summary>
public class DeviceInput
{
    public string? Name { get; set; }

    public DeviceType? Type { get; set; }

    public int? RoomId { get; set; }

    public DeviceSource Source { get; set; } = DeviceSource.Manual;

    public string? IpAddress { get; set; }

    public string? MacAddress { get; set; }

    public string? Brand { get; set; }

    public string? Model { get; set; }

    public string? Notes { get; set; }

    public int? ParentDeviceId { get; set; }

    public string? UplinkPort { get; set; }

    /// <summary>以下 LAN 欄位只對路由器 / 數據機有效，其他類型會被忽略</summary>
    public string? LanIpAddress { get; set; }

    public int? LanPrefixLength { get; set; }

    public string? DhcpRangeStart { get; set; }

    public string? DhcpRangeEnd { get; set; }

    public List<HaEntityInput> HaEntities { get; set; } = new();
}

public class HaEntityInput
{
    public string? EntityId { get; set; }

    public HaEntityRole Role { get; set; }
}
