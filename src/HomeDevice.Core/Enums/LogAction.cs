using System.ComponentModel.DataAnnotations;

namespace HomeDevice.Core.Enums;

public enum LogAction
{
    [Display(Name = "新增")] Create,
    [Display(Name = "修改")] Update,
    [Display(Name = "刪除")] Delete,
    [Display(Name = "開啟")] TurnOn,
    [Display(Name = "關閉")] TurnOff,
    [Display(Name = "狀態變更")] StatusChanged
}
