using System.ComponentModel.DataAnnotations;

namespace HomeDevice.Core.Enums;

/// <summary>設備資料來源：手動建立，或對應到 Home Assistant 實體</summary>
public enum DeviceSource
{
    [Display(Name = "手動")] Manual,
    [Display(Name = "Home Assistant")] HomeAssistant
}
