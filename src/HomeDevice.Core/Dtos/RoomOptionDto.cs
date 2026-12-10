namespace HomeDevice.Core.Dtos;

/// <summary>下拉選單用的房間（含樓層）</summary>
public record RoomOptionDto(int Id, string Name, int FloorId, string FloorName);
