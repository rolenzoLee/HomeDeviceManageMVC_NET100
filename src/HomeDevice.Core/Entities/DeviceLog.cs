using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Entities;

/// <summary>設備異動紀錄（稽核軌跡）。Old/New 以 JSON 儲存變動的欄位。</summary>
public class DeviceLog : ICreationAudited
{
    public long Id { get; set; }

    public int DeviceId { get; set; }

    public Device Device { get; set; } = null!;

    /// <summary>操作者。尚未實作登入，目前一律為 null。</summary>
    public int? UserId { get; set; }

    public LogAction Action { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    /// <summary>UTC</summary>
    public DateTime CreatedAt { get; set; }
}
