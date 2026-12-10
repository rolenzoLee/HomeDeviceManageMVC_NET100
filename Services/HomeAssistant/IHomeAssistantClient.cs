namespace HomeDeviceManageMVC_NET100.Services.HomeAssistant
{
    public interface IHomeAssistantClient
    {
        /// <summary>取得所有實體狀態</summary>
        /// <exception cref="HomeAssistantUnavailableException">HA 無法連線或回傳錯誤</exception>
        Task<IReadOnlyList<HaEntityState>> GetStatesAsync(CancellationToken cancellationToken = default);

        /// <summary>取得單一實體狀態，實體不存在時回傳 null</summary>
        /// <exception cref="HomeAssistantUnavailableException">HA 無法連線或回傳錯誤</exception>
        Task<HaEntityState?> GetStateAsync(string entityId, CancellationToken cancellationToken = default);
    }
}
