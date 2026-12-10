namespace HomeDevice.Core.Common;

/// <summary>
/// Service 操作結果。驗證失敗以 Errors（欄位名稱 → 訊息）回傳而不是丟例外，
/// 欄位名稱與表單 ViewModel 的屬性名稱一致，Controller 可直接放進 ModelState。
/// </summary>
public class ServiceResult
{
    private static readonly IReadOnlyDictionary<string, string> NoErrors = new Dictionary<string, string>();

    protected ServiceResult(bool notFound, IReadOnlyDictionary<string, string>? errors)
    {
        NotFound = notFound;
        Errors = errors ?? NoErrors;
    }

    public bool Succeeded => !NotFound && Errors.Count == 0;

    public bool NotFound { get; }

    public IReadOnlyDictionary<string, string> Errors { get; }

    public static ServiceResult Success() => new(false, null);

    public static ServiceResult NotFoundResult() => new(true, null);

    public static ServiceResult Failure(string field, string message) => Failure(new Dictionary<string, string> { [field] = message });

    public static ServiceResult Failure(IReadOnlyDictionary<string, string> errors) => new(false, errors);
}

public sealed class ServiceResult<T> : ServiceResult
{
    private ServiceResult(T? value, bool notFound, IReadOnlyDictionary<string, string>? errors)
        : base(notFound, errors)
    {
        Value = value;
    }

    /// <summary>成功時的結果值</summary>
    public T? Value { get; }

    public static ServiceResult<T> Success(T value) => new(value, false, null);

    public static new ServiceResult<T> NotFoundResult() => new(default, true, null);

    public static new ServiceResult<T> Failure(string field, string message) => Failure(new Dictionary<string, string> { [field] = message });

    public static new ServiceResult<T> Failure(IReadOnlyDictionary<string, string> errors) => new(default, false, errors);
}
