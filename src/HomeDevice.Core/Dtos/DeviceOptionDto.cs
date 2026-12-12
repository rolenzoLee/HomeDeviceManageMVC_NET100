using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Dtos;

/// <summary>下拉選單用的設備選項</summary>
public record DeviceOptionDto(int Id, string Name, DeviceType Type, string FloorName);
