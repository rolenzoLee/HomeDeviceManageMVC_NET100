using System.ComponentModel.DataAnnotations;

namespace HomeDevice.Core.Enums;

/// <summary>HA 實體在設備上扮演的角色（一台 DHT 會有溫度與濕度兩個實體）</summary>
public enum HaEntityRole
{
    [Display(Name = "溫度")] Temperature,
    [Display(Name = "濕度")] Humidity,
    [Display(Name = "PM2.5")] Pm25,
    [Display(Name = "開關")] Switch,
    [Display(Name = "攝影機")] Camera
}
