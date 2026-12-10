using HomeDevice.Core.Dtos;
using HomeDevice.Core.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HomeDeviceManageMVC_NET100.ViewModels;

/// <summary>
/// 設備查詢頁。篩選欄位放在最上層（而不是包一層 Query），
/// 讓 GET 表單產生 ?Name=&amp;Type= 這種乾淨的網址，並能直接繫結回 <see cref="DeviceQuery"/>。
/// </summary>
public class DeviceSearchViewModel
{
    public string? Name { get; set; }

    public DeviceType? Type { get; set; }

    public ConnectionStatus? Status { get; set; }

    public int? FloorId { get; set; }

    public int? RoomId { get; set; }

    /// <summary>是否有任何篩選條件（用來區分「尚無設備」與「查無符合條件」）</summary>
    public bool HasFilter { get; set; }

    public IReadOnlyList<DeviceListItemViewModel> Devices { get; set; } = [];

    public IEnumerable<SelectListItem> FloorOptions { get; set; } = [];

    public IEnumerable<SelectListItem> RoomOptions { get; set; } = [];

    public static DeviceSearchViewModel From(DeviceQuery query) => new()
    {
        Name = query.Name,
        Type = query.Type,
        Status = query.Status,
        FloorId = query.FloorId,
        RoomId = query.RoomId,
        HasFilter = query.HasAnyFilter
    };
}
