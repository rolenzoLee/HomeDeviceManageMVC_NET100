using System.ComponentModel.DataAnnotations;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HomeDeviceManageMVC_NET100.ViewModels;

/// <summary>新增 / 編輯共用的表單。屬性名稱與 DeviceInput 一致，Service 回傳的錯誤可直接對應欄位。</summary>
public class DeviceFormViewModel
{
    /// <summary>表單固定顯示的 HA 實體列數（空白列會被忽略）</summary>
    public const int HaEntityRowCount = 3;

    public int? Id { get; set; }

    [Display(Name = "設備名稱")]
    [Required(ErrorMessage = "請輸入設備名稱")]
    [StringLength(Device.NameMaxLength, ErrorMessage = "設備名稱不可超過 {1} 個字")]
    public string? Name { get; set; }

    [Display(Name = "類型")]
    [Required(ErrorMessage = "請選擇設備類型")]
    public DeviceType? Type { get; set; }

    [Display(Name = "房間")]
    [Required(ErrorMessage = "請選擇房間")]
    public int? RoomId { get; set; }

    [Display(Name = "資料來源")]
    public DeviceSource Source { get; set; } = DeviceSource.Manual;

    [Display(Name = "IP 位址")]
    [StringLength(Device.IpAddressMaxLength)]
    public string? IpAddress { get; set; }

    [Display(Name = "MAC 位址")]
    [StringLength(Device.MacAddressMaxLength)]
    public string? MacAddress { get; set; }

    [Display(Name = "品牌")]
    [StringLength(Device.BrandMaxLength, ErrorMessage = "品牌不可超過 {1} 個字")]
    public string? Brand { get; set; }

    [Display(Name = "型號")]
    [StringLength(Device.ModelMaxLength, ErrorMessage = "型號不可超過 {1} 個字")]
    public string? Model { get; set; }

    [Display(Name = "說明")]
    [StringLength(Device.NotesMaxLength, ErrorMessage = "說明不可超過 {1} 個字")]
    public string? Notes { get; set; }

    [Display(Name = "上游設備")]
    public int? ParentDeviceId { get; set; }

    [Display(Name = "上游連接埠")]
    [StringLength(Device.UplinkPortMaxLength)]
    public string? UplinkPort { get; set; }

    [Display(Name = "LAN IP")]
    [StringLength(Device.IpAddressMaxLength)]
    public string? LanIpAddress { get; set; }

    [Display(Name = "前綴長度")]
    [Range(1, 32, ErrorMessage = "前綴長度要在 1 到 32 之間")]
    public int? LanPrefixLength { get; set; }

    [Display(Name = "DHCP 起始")]
    [StringLength(Device.IpAddressMaxLength)]
    public string? DhcpRangeStart { get; set; }

    [Display(Name = "DHCP 結束")]
    [StringLength(Device.IpAddressMaxLength)]
    public string? DhcpRangeEnd { get; set; }

    [Display(Name = "Home Assistant 實體")]
    public List<HaEntityFormRow> HaEntities { get; set; } = [];

    [ValidateNever]
    public IEnumerable<SelectListItem> RoomOptions { get; set; } = [];

    [ValidateNever]
    public IEnumerable<SelectListItem> UplinkOptions { get; set; } = [];

    public DeviceInput ToInput() => new()
    {
        Name = Name,
        Type = Type,
        RoomId = RoomId,
        Source = Source,
        IpAddress = IpAddress,
        MacAddress = MacAddress,
        Brand = Brand,
        Model = Model,
        Notes = Notes,
        ParentDeviceId = ParentDeviceId,
        UplinkPort = UplinkPort,
        LanIpAddress = LanIpAddress,
        LanPrefixLength = LanPrefixLength,
        DhcpRangeStart = DhcpRangeStart,
        DhcpRangeEnd = DhcpRangeEnd,
        HaEntities = HaEntities
            .Select(r => new HaEntityInput { EntityId = r.EntityId, Role = r.Role })
            .ToList()
    };

    public static DeviceFormViewModel From(DeviceDetailsDto dto) => new()
    {
        Id = dto.Id,
        Name = dto.Name,
        Type = dto.Type,
        RoomId = dto.RoomId,
        Source = dto.Source,
        IpAddress = dto.IpAddress,
        MacAddress = dto.MacAddress,
        Brand = dto.Brand,
        Model = dto.Model,
        Notes = dto.Notes,
        ParentDeviceId = dto.ParentDeviceId,
        UplinkPort = dto.UplinkPort,
        LanIpAddress = dto.LanIpAddress,
        LanPrefixLength = dto.LanPrefixLength,
        DhcpRangeStart = dto.DhcpRangeStart,
        DhcpRangeEnd = dto.DhcpRangeEnd,
        HaEntities = dto.HaEntities.Select(e => new HaEntityFormRow { EntityId = e.EntityId, Role = e.Role }).ToList()
    };

    /// <summary>補空白列到固定列數，讓使用者可以新增實體</summary>
    public void PadHaEntityRows()
    {
        while (HaEntities.Count < HaEntityRowCount)
        {
            HaEntities.Add(new HaEntityFormRow());
        }
    }
}

public class HaEntityFormRow
{
    [Display(Name = "實體 ID")]
    [StringLength(HaEntity.EntityIdMaxLength)]
    public string? EntityId { get; set; }

    [Display(Name = "角色")]
    public HaEntityRole Role { get; set; }
}
