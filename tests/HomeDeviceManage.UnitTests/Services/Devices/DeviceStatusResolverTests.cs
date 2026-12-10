using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;

namespace HomeDeviceManage.UnitTests.Services.Devices;

public class DeviceStatusResolverTests
{
    [Theory]
    [InlineData("on", DeviceStatus.Online)]
    [InlineData("off", DeviceStatus.Online)] // 開關關閉仍代表設備在線
    [InlineData("23.5", DeviceStatus.Online)]
    [InlineData("unavailable", DeviceStatus.Offline)]
    [InlineData("UNAVAILABLE", DeviceStatus.Offline)]
    [InlineData("unknown", DeviceStatus.Unknown)]
    [InlineData("", DeviceStatus.Unknown)]
    public void FromEntity_HaState_MapsToDeviceStatus(string haState, DeviceStatus expected)
    {
        var entity = new HaEntityState { EntityId = "sensor.test", State = haState };

        var status = DeviceStatusResolver.FromEntity(entity);

        status.ShouldBe(expected);
    }

    [Fact]
    public void FromEntity_EntityMissing_ReturnsUnknown()
    {
        DeviceStatusResolver.FromEntity(null).ShouldBe(DeviceStatus.Unknown);
    }

    [Fact]
    public void Resolve_NoEntityIds_ReturnsUnknown()
    {
        var status = DeviceStatusResolver.Resolve([], new Dictionary<string, HaEntityState>());

        status.ShouldBe(DeviceStatus.Unknown);
    }

    [Fact]
    public void Resolve_OneEntityOnlineOtherOffline_ReturnsOnline()
    {
        // DHT 溫濕度感測器：溫度正常、濕度實體暫時 unavailable，仍視為在線
        var states = States(("sensor.temp", "24.1"), ("sensor.humidity", "unavailable"));

        var status = DeviceStatusResolver.Resolve(["sensor.temp", "sensor.humidity"], states);

        status.ShouldBe(DeviceStatus.Online);
    }

    [Fact]
    public void Resolve_AllEntitiesUnavailable_ReturnsOffline()
    {
        var states = States(("sensor.temp", "unavailable"), ("sensor.humidity", "unavailable"));

        var status = DeviceStatusResolver.Resolve(["sensor.temp", "sensor.humidity"], states);

        status.ShouldBe(DeviceStatus.Offline);
    }

    [Fact]
    public void Resolve_OfflineAndMissingEntity_ReturnsOffline()
    {
        var states = States(("sensor.temp", "unavailable"));

        var status = DeviceStatusResolver.Resolve(["sensor.temp", "sensor.not_exist"], states);

        status.ShouldBe(DeviceStatus.Offline);
    }

    [Fact]
    public void Resolve_AllEntitiesMissing_ReturnsUnknown()
    {
        var status = DeviceStatusResolver.Resolve(["sensor.not_exist"], States());

        status.ShouldBe(DeviceStatus.Unknown);
    }

    private static Dictionary<string, HaEntityState> States(params (string EntityId, string State)[] items) =>
        items.ToDictionary(
            i => i.EntityId,
            i => new HaEntityState { EntityId = i.EntityId, State = i.State });
}
