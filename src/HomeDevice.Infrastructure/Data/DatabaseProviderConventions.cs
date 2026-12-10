using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HomeDevice.Infrastructure.Data;

/// <summary>
/// 與資料庫供應商（PostgreSQL）相關的細節集中在這裡；
/// 供應商本身只在 <see cref="DependencyInjection.AddInfrastructure"/> 決定（UseNpgsql）。
/// </summary>
internal static class DatabaseProviderConventions
{
    /// <summary>
    /// 「同房間設備名稱唯一」部分索引的篩選條件：只限制未刪除的設備，軟刪除後名稱可以重複使用。
    /// PostgreSQL 的 boolean 寫法；若換成 SQLite / SQL Server 要改成 "\"IsDeleted\" = 0" / "[IsDeleted] = 0"。
    /// </summary>
    public const string ActiveDeviceIndexFilter = "\"IsDeleted\" = false";

    public const string DeviceNameInRoomIndex = "IX_Devices_RoomId_NormalizedName";
    public const string HaEntityIdIndex = "IX_HaEntities_EntityId";

    /// <summary>LIKE / ILIKE 的跳脫字元</summary>
    public const string LikeEscapeCharacter = "\\";

    /// <summary>判斷是否為唯一索引衝突，並回傳衝突的索引名稱</summary>
    public static bool IsUniqueViolation(DbUpdateException exception, out string? constraintName)
    {
        if (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            constraintName = pg.ConstraintName;
            return true;
        }

        constraintName = null;
        return false;
    }
}
