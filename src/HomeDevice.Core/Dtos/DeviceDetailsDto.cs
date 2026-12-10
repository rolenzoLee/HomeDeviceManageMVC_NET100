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
    public ConnectionStatus Status { get; init; }
    public DateTime? LastSeenAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    public IReadOnlyList<HaEntityDto> HaEntities { get; init; } = [];
}

public record HaEntityDto(string EntityId, HaEntityRole Role);
