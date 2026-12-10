using Microsoft.Extensions.Logging;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;

namespace HomeDevice.Core.Services
{
    public class DeviceService : IDeviceService
    {
        private readonly IDeviceRepository _repository;
        private readonly IHomeAssistantClient _homeAssistant;
        private readonly ILogger<DeviceService> _logger;

        public DeviceService(
            IDeviceRepository repository,
            IHomeAssistantClient homeAssistant,
            ILogger<DeviceService> logger)
        {
            _repository = repository;
            _homeAssistant = homeAssistant;
            _logger = logger;
        }

        public async Task<IReadOnlyList<DeviceViewModel>> SearchAsync(
            DeviceSearchRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var devices = await _repository.GetActiveAsync(cancellationToken);

            IEnumerable<Device> query = devices;
            if (!string.IsNullOrWhiteSpace(request.Name))
            {
                query = query.Where(d => d.Name.Contains(request.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(request.Type))
            {
                query = query.Where(d => string.Equals(d.Type, request.Type.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            var matched = query.ToList();
            var states = matched.Count == 0
                ? new Dictionary<string, HaEntityState>()
                : await LoadStatesAsync(cancellationToken);

            var result = matched.Select(d => ToViewModel(d, DeviceStatusResolver.Resolve(d.HaEntityIds, states)));

            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                // 無法辨識的狀態值不會符合任何設備，直接回傳空集合
                if (!Enum.TryParse<DeviceStatus>(request.Status.Trim(), ignoreCase: true, out var status))
                {
                    return Array.Empty<DeviceViewModel>();
                }

                result = result.Where(vm => vm.Status == status);
            }

            return result.ToList();
        }

        public async Task<DeviceViewModel> CreateAsync(
            CreateDeviceRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
            ArgumentException.ThrowIfNullOrWhiteSpace(request.Type);

            var name = request.Name.Trim();
            var room = string.IsNullOrWhiteSpace(request.Room) ? null : request.Room.Trim();

            var existing = await _repository.GetActiveAsync(cancellationToken);
            var duplicated = existing.Any(d =>
                string.Equals(d.Room, room, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
            if (duplicated)
            {
                throw new DeviceNameConflictException(name, room);
            }

            var device = await _repository.AddAsync(new Device
            {
                Name = name,
                Type = request.Type.Trim(),
                Floor = request.Floor?.Trim(),
                Room = room,
                HaEntityIds = request.HaEntityIds
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList()
            }, cancellationToken);

            return ToViewModel(device, DeviceStatus.Unknown);
        }

        public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var device = await _repository.GetByIdAsync(id, cancellationToken);
            if (device is null || device.IsDeleted)
            {
                return false;
            }

            device.IsDeleted = true;
            await _repository.UpdateAsync(device, cancellationToken);
            return true;
        }

        private async Task<IReadOnlyDictionary<string, HaEntityState>> LoadStatesAsync(CancellationToken cancellationToken)
        {
            try
            {
                var states = await _homeAssistant.GetStatesAsync(cancellationToken);
                return states
                    .GroupBy(s => s.EntityId, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            }
            catch (HomeAssistantUnavailableException ex)
            {
                // HA 掛掉時頁面仍可使用，所有設備狀態顯示為 Unknown
                _logger.LogWarning(ex, "無法取得 Home Assistant 狀態，設備狀態將顯示為 Unknown。");
                return new Dictionary<string, HaEntityState>();
            }
        }

        private static DeviceViewModel ToViewModel(Device device, DeviceStatus status) => new()
        {
            DeviceId = device.Id,
            DeviceName = device.Name,
            Type = device.Type,
            Floor = device.Floor,
            Room = device.Room,
            Status = status
        };
    }
}
