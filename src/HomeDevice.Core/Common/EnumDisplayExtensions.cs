using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace HomeDevice.Core.Common;

public static class EnumDisplayExtensions
{
    /// <summary>取得列舉值的 [Display(Name)]，沒有標註時回傳列舉名稱</summary>
    public static string GetDisplayName(this Enum value)
    {
        var member = value.GetType().GetField(value.ToString());
        return member?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
    }
}
