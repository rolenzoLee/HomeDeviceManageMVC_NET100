namespace HomeDevice.Core.Options;

/// <summary>功能開關（appsettings 的 Features 區段）</summary>
public class FeatureOptions
{
    public const string SectionName = "Features";

    /// <summary>是否允許從系統控制智慧開關（之後的開關控制功能會檢查這個設定）。預設關閉，需要的環境再明確開啟。</summary>
    public bool AllowSwitchControl { get; set; }
}
