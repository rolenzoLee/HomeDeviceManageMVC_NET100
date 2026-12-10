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

    public List<HaEntityInput> HaEntities { get; set; } = new();
}

public class HaEntityInput
{
    public string? EntityId { get; set; }

    public HaEntityRole Role { get; set; }
}
