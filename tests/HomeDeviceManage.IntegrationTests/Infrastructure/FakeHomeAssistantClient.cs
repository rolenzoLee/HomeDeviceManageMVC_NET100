using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using System.Collections.Concurrent;

namespace HomeDeviceManage.IntegrationTests.Infrastructure;

/// <summary>
/// 取代真實 HA 的假實作，整合測試不會連到你家的 Home Assistant
/// </summary>
public sealed class FakeHomeAssistantClient : IHomeAssistantClient
{
    private readonly ConcurrentDictionary<string, HaEntityState> _states = new(StringComparer.OrdinalIgnoreCase);

    public bool IsAvailable { get; set; } = true;

    public void SetState(string entityId, string state) =>
        _states[entityId] = new HaEntityState { EntityId = entityId, State = state };

    public Task<IReadOnlyList<HaEntityState>> GetStatesAsync(CancellationToken cancellationToken = default)
    {
        EnsureAvailable();
        IReadOnlyList<HaEntityState> result = _states.Values.ToList();
        return Task.FromResult(result);
    }

    public Task<HaEntityState?> GetStateAsync(string entityId, CancellationToken cancellationToken = default)
    {
        EnsureAvailable();
        return Task.FromResult(_states.GetValueOrDefault(entityId));
    }

    private void EnsureAvailable()
    {
        if (!IsAvailable)
        {
            throw new HomeAssistantUnavailableException("Fake HA is down.");
        }
    }
}
