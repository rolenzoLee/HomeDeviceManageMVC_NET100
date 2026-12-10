namespace HomeDevice.Core.Common;

/// <summary>違反了哪一個唯一性約束</summary>
public enum UniqueConstraint
{
    Unknown,
    DeviceNameInRoom,
    HaEntityId
}

/// <summary>
/// 寫入時違反資料庫唯一索引。由 Repository 把資料庫專屬的例外（例如 DbUpdateException）轉成這個例外，
/// 讓 Core 不必參考 EF Core。用來處理「檢查通過但同時有人寫入」的競態情況。
/// </summary>
public class UniqueConstraintException : Exception
{
    public UniqueConstraintException(UniqueConstraint constraint, Exception? innerException = null)
        : base($"違反唯一性約束：{constraint}", innerException)
    {
        Constraint = constraint;
    }

    public UniqueConstraint Constraint { get; }
}
