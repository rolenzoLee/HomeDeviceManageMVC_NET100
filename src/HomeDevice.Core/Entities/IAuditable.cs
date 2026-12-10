namespace HomeDevice.Core.Entities;

/// <summary>建立時間由 DbContext 在 SaveChanges 時自動填入（UTC）</summary>
public interface ICreationAudited
{
    DateTime CreatedAt { get; set; }
}

/// <summary>建立與更新時間皆由 DbContext 自動維護（UTC）</summary>
public interface IAuditable : ICreationAudited
{
    DateTime UpdatedAt { get; set; }
}
