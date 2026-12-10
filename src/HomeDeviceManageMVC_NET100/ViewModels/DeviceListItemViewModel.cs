using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Enums;

namespace HomeDeviceManageMVC_NET100.ViewModels;

public class DeviceListItemViewModel
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string TypeName { get; init; } = string.Empty;
    public string FloorName { get; init; } = string.Empty;
    public string RoomName { get; init; } = string.Empty;
    public string SourceName { get; init; } = string.Empty;
    public ConnectionStatus Status { get; init; }
    public string StatusName => Status.GetDisplayName();
    public DateTime? LastSeenAt { get; init; }

    public static DeviceListItemViewModel From(DeviceSummaryDto dto) => new()
    {
        Id = dto.Id,
        Name = dto.Name,
        TypeName = dto.Type.GetDisplayName(),
        FloorName = dto.FloorName,
        RoomName = dto.RoomName,
        SourceName = dto.Source.GetDisplayName(),
        Status = dto.Status,
        LastSeenAt = dto.LastSeenAt
    };
}
