namespace HomeDeviceManage.IntegrationTests.Infrastructure;

/// <summary>可控制的時間，用來驗證 CreatedAt / UpdatedAt</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
