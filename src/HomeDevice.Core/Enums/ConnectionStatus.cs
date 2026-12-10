using System.ComponentModel.DataAnnotations;

namespace HomeDevice.Core.Enums;

/// <summary>設備連線狀態。HA 來源的設備會在查詢時以 HA 即時狀態覆蓋。</summary>
public enum ConnectionStatus
{
    [Display(Name = "在線")] Online,
    [Display(Name = "離線")] Offline,
    [Display(Name = "未知")] Unknown
}
