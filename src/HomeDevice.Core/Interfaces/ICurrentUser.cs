namespace HomeDevice.Core.Interfaces;

/// <summary>目前的操作者。Core 只需要知道「是誰」，不需要知道身分從哪裡來（IAP、本機開發…）。</summary>
public interface ICurrentUser
{
    /// <summary>登入者的 Email；不是由使用者觸發的操作（例如背景工作）為 null</summary>
    string? Email { get; }
}
