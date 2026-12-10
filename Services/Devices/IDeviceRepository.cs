using HomeDeviceManageMVC_NET100.Models.Device;

namespace HomeDeviceManageMVC_NET100.Services.Devices
{
    /// <summary>
    /// 設備資料存取。目前是記憶體實作，導入 EF Core 後換成資料庫實作即可，Service 與測試不用改。
    /// </summary>
    public interface IDeviceRepository
    {
        /// <summary>取得未刪除的設備</summary>
        Task<IReadOnlyList<Device>> GetActiveAsync(CancellationToken cancellationToken = default);

        Task<Device?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

        Task<Device> AddAsync(Device device, CancellationToken cancellationToken = default);

        Task UpdateAsync(Device device, CancellationToken cancellationToken = default);
    }
}
