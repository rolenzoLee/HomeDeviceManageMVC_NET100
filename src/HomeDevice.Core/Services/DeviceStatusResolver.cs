using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;

namespace HomeDevice.Core.Services
{
    /// <summary>
    /// 把 HA 實體狀態轉成設備連線狀態的純函式，方便單元測試
    /// </summary>
    public static class DeviceStatusResolver
    {
        /// <summary>
        /// 單一實體：找不到或 state=unknown → Unknown；state=unavailable → Offline；其他 → Online
        /// </summary>
        public static DeviceStatus FromEntity(HaEntityState? entity)
        {
            if (entity is null || string.IsNullOrWhiteSpace(entity.State))
            {
                return DeviceStatus.Unknown;
            }

            return entity.State.Trim().ToLowerInvariant() switch
            {
                "unavailable" => DeviceStatus.Offline,
                "unknown" => DeviceStatus.Unknown,
                _ => DeviceStatus.Online
            };
        }

        /// <summary>
        /// 多個實體彙總：任一 Online → Online；否則任一 Offline → Offline；其餘 Unknown
        /// </summary>
        public static DeviceStatus Resolve(
            IEnumerable<string> entityIds,
            IReadOnlyDictionary<string, HaEntityState> statesByEntityId)
        {
            var statuses = entityIds
                .Select(id => FromEntity(statesByEntityId.GetValueOrDefault(id)))
                .ToList();

            if (statuses.Contains(DeviceStatus.Online))
            {
                return DeviceStatus.Online;
            }

            return statuses.Contains(DeviceStatus.Offline) ? DeviceStatus.Offline : DeviceStatus.Unknown;
        }
    }
}
