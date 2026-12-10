using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Entities;

/// <summary>設備對應的 Home Assistant 實體，例如 sensor.living_room_temperature</summary>
public class HaEntity
{
    public const int EntityIdMaxLength = 100;

    public int Id { get; set; }

    public int DeviceId { get; set; }

    public Device Device { get; set; } = null!;

    /// <summary>HA entity_id（全系統唯一）</summary>
    public string EntityId { get; set; } = string.Empty;

    public HaEntityRole Role { get; set; }
}
