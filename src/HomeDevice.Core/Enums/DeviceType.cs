using System.ComponentModel.DataAnnotations;

namespace HomeDevice.Core.Enums;

public enum DeviceType
{
    [Display(Name = "路由器")] Router,
    [Display(Name = "網路交換器")] NetworkSwitch,
    [Display(Name = "電腦")] PC,
    [Display(Name = "溫濕度感測器")] TempHumiditySensor,
    [Display(Name = "PM2.5 感測器")] Pm25Sensor,
    [Display(Name = "智慧開關")] SmartSwitch,
    [Display(Name = "攝影機")] Camera,
    [Display(Name = "其他 IoT")] OtherIoT
}
