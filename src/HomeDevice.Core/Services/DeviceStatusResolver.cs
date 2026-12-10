using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;

namespace HomeDevice.Core.Services;

/// <summary>
/// 把 HA 實體狀態轉成設備連線狀態的純函式，方便單元測試
/// </summary>
public static class DeviceStatusResolver
{
    /// <summary>
    /// 單一實體：找不到或 state=unknown → Unknown；state=unavailable → Offline；其他 → Online
    /// </summary>
    public static ConnectionStatus FromEntity(HaEntityState? entity)
    {
        if (entity is null || string.IsNullOrWhiteSpace(entity.State))
        {
            return ConnectionStatus.Unknown;
        }

        return entity.State.Trim().ToLowerInvariant() switch
        {
            "unavailable" => ConnectionStatus.Offline,
            "unknown" => ConnectionStatus.Unknown,
            _ => ConnectionStatus.Online
        };
    }

    /// <summary>
    /// 多個實體彙總：任一 Online → Online；否則任一 Offline → Offline；其餘 Unknown
    /// </summary>
    public static ConnectionStatus Resolve(
        IEnumerable<string> entityIds,
        IReadOnlyDictionary<string, HaEntityState> statesByEntityId)
    {
        var statuses = entityIds
            .Select(id => FromEntity(statesByEntityId.GetValueOrDefault(id)))
            .ToList();

        if (statuses.Contains(ConnectionStatus.Online))
        {
            return ConnectionStatus.Online;
        }

        return statuses.Contains(ConnectionStatus.Offline) ? ConnectionStatus.Offline : ConnectionStatus.Unknown;
    }
}
