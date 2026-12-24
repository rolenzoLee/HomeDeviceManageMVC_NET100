using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Entities;

/// <summary>設備異動紀錄（稽核軌跡）。Old/New 以 JSON 儲存變動的欄位。</summary>
public class DeviceLog : ICreationAudited
{
    public const int UserEmailMaxLength = 320;

    public long Id { get; set; }

    public int DeviceId { get; set; }

    public Device Device { get; set; } = null!;

    /// <summary>未使用（一律為 null），操作者記在 <see cref="UserEmail"/>。保留欄位，讓前一版程式在部署期間與退版後仍能寫入。</summary>
    public int? UserId { get; set; }

    /// <summary>操作者的 Email；加入登入驗證之前的紀錄為 null</summary>
    public string? UserEmail { get; set; }

    public LogAction Action { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    /// <summary>UTC</summary>
    public DateTime CreatedAt { get; set; }
}
