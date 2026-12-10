using System.Collections.Concurrent;
using HomeDeviceManageMVC_NET100.Models.Device;

namespace HomeDeviceManageMVC_NET100.Services.Devices
{
    /// <summary>
    /// 暫時的記憶體儲存，重啟後資料會消失。之後由 EF Core 實作取代。
    /// </summary>
    public class InMemoryDeviceRepository : IDeviceRepository
    {
        private readonly ConcurrentDictionary<int, Device> _devices = new();
        private int _nextId;

        public Task<IReadOnlyList<Device>> GetActiveAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Device> result = _devices.Values
                .Where(d => !d.IsDeleted)
                .OrderBy(d => d.Id)
                .ToList();
            return Task.FromResult(result);
        }

        public Task<Device?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            _devices.TryGetValue(id, out var device);
            return Task.FromResult(device);
        }

        public Task<Device> AddAsync(Device device, CancellationToken cancellationToken = default)
        {
            device.Id = Interlocked.Increment(ref _nextId);
            _devices[device.Id] = device;
            return Task.FromResult(device);
        }

        public Task UpdateAsync(Device device, CancellationToken cancellationToken = default)
        {
            _devices[device.Id] = device;
            return Task.CompletedTask;
        }
    }
}
