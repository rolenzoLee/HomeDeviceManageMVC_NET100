using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Services;

namespace HomeDeviceManage.UnitTests.Services.Devices;

public class DeviceStatusResolverTests
{
    [Theory]
    [InlineData("on", ConnectionStatus.Online)]
    [InlineData("off", ConnectionStatus.Online)] // 開關關閉仍代表設備在線
    [InlineData("23.5", ConnectionStatus.Online)]
    [InlineData("unavailable", ConnectionStatus.Offline)]
    [InlineData("UNAVAILABLE", ConnectionStatus.Offline)]
    [InlineData("unknown", ConnectionStatus.Unknown)]
    [InlineData("", ConnectionStatus.Unknown)]
    public void FromEntity_HaState_MapsToDeviceStatus(string haState, ConnectionStatus expected)
    {
        var entity = new HaEntityState { EntityId = "sensor.test", State = haState };

        var status = DeviceStatusResolver.FromEntity(entity);

        status.ShouldBe(expected);
    }

    [Fact]
    public void FromEntity_EntityMissing_ReturnsUnknown()
    {
        DeviceStatusResolver.FromEntity(null).ShouldBe(ConnectionStatus.Unknown);
    }

    [Fact]
    public void Resolve_NoEntityIds_ReturnsUnknown()
    {
        var status = DeviceStatusResolver.Resolve([], new Dictionary<string, HaEntityState>());

        status.ShouldBe(ConnectionStatus.Unknown);
    }

    [Fact]
    public void Resolve_OneEntityOnlineOtherOffline_ReturnsOnline()
    {
        // DHT 溫濕度感測器：溫度正常、濕度實體暫時 unavailable，仍視為在線
        var states = States(("sensor.temp", "24.1"), ("sensor.humidity", "unavailable"));

        var status = DeviceStatusResolver.Resolve(["sensor.temp", "sensor.humidity"], states);

        status.ShouldBe(ConnectionStatus.Online);
    }

    [Fact]
    public void Resolve_AllEntitiesUnavailable_ReturnsOffline()
    {
        var states = States(("sensor.temp", "unavailable"), ("sensor.humidity", "unavailable"));

        var status = DeviceStatusResolver.Resolve(["sensor.temp", "sensor.humidity"], states);

        status.ShouldBe(ConnectionStatus.Offline);
    }

    [Fact]
    public void Resolve_OfflineAndMissingEntity_ReturnsOffline()
    {
        var states = States(("sensor.temp", "unavailable"));

        var status = DeviceStatusResolver.Resolve(["sensor.temp", "sensor.not_exist"], states);

        status.ShouldBe(ConnectionStatus.Offline);
    }

    [Fact]
    public void Resolve_AllEntitiesMissing_ReturnsUnknown()
    {
        var status = DeviceStatusResolver.Resolve(["sensor.not_exist"], States());

        status.ShouldBe(ConnectionStatus.Unknown);
    }

    private static Dictionary<string, HaEntityState> States(params (string EntityId, string State)[] items) =>
        items.ToDictionary(
            i => i.EntityId,
            i => new HaEntityState { EntityId = i.EntityId, State = i.State });
}
