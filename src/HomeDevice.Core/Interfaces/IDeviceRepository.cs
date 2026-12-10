using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;

namespace HomeDevice.Core.Interfaces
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
