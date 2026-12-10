using HomeDevice.Infrastructure.HomeAssistant;
using HomeDevice.Infrastructure.Repositories;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;

namespace HomeDeviceManage.UnitTests.Services.Devices;

public class DeviceServiceTests
{
    private readonly InMemoryDeviceRepository _repository = new();
    private readonly IHomeAssistantClient _homeAssistant = Substitute.For<IHomeAssistantClient>();
    private readonly DeviceService _sut;

    public DeviceServiceTests()
    {
        GivenHaStates();
        _sut = new DeviceService(_repository, _homeAssistant, NullLogger<DeviceService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- SearchAsync ----------

    [Fact]
    public async Task SearchAsync_NoFilter_ReturnsAllActiveDevices()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳");
        await SeedAsync("主臥開關", "Switch", "主臥");

        var result = await _sut.SearchAsync(new DeviceSearchRequest(), Ct);

        result.Count.ShouldBe(2);
    }

    [Fact]
    public async Task SearchAsync_NameFilter_MatchesPartialCaseInsensitive()
    {
        await SeedAsync("Living Room PM2.5", "Sensor", "客廳");
        await SeedAsync("Bedroom Switch", "Switch", "主臥");

        var result = await _sut.SearchAsync(new DeviceSearchRequest { Name = "living" }, Ct);

        result.ShouldHaveSingleItem().DeviceName.ShouldBe("Living Room PM2.5");
    }

    [Fact]
    public async Task SearchAsync_TypeFilter_MatchesExactCaseInsensitive()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳");
        await SeedAsync("主臥開關", "Switch", "主臥");

        var result = await _sut.SearchAsync(new DeviceSearchRequest { Type = "switch" }, Ct);

        result.ShouldHaveSingleItem().DeviceName.ShouldBe("主臥開關");
    }

    [Fact]
    public async Task SearchAsync_StatusFilter_ReturnsOnlyMatchingStatus()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳", "sensor.living_temp");
        await SeedAsync("主臥開關", "Switch", "主臥", "switch.bedroom");
        GivenHaStates(("sensor.living_temp", "24.5"), ("switch.bedroom", "unavailable"));

        var result = await _sut.SearchAsync(new DeviceSearchRequest { Status = "offline" }, Ct);

        var device = result.ShouldHaveSingleItem();
        device.DeviceName.ShouldBe("主臥開關");
        device.Status.ShouldBe(DeviceStatus.Offline);
    }

    [Fact]
    public async Task SearchAsync_InvalidStatusFilter_ReturnsEmpty()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳");

        var result = await _sut.SearchAsync(new DeviceSearchRequest { Status = "Broken" }, Ct);

        result.ShouldBeEmpty();
    }

    [Fact]
    public async Task SearchAsync_HaReturnsStates_MapsStatusPerDevice()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳", "sensor.living_temp", "sensor.living_humidity");
        GivenHaStates(("sensor.living_temp", "24.5"), ("sensor.living_humidity", "60"));

        var result = await _sut.SearchAsync(new DeviceSearchRequest(), Ct);

        result.ShouldHaveSingleItem().Status.ShouldBe(DeviceStatus.Online);
    }

    [Fact]
    public async Task SearchAsync_HaUnavailable_ReturnsDevicesWithUnknownStatus()
    {
        await SeedAsync("客廳溫濕度", "Sensor", "客廳", "sensor.living_temp");
        _homeAssistant.GetStatesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HomeAssistantUnavailableException("down"));

        var result = await _sut.SearchAsync(new DeviceSearchRequest(), Ct);

        result.ShouldHaveSingleItem().Status.ShouldBe(DeviceStatus.Unknown);
    }

    [Fact]
    public async Task SearchAsync_NoDeviceMatched_DoesNotCallHomeAssistant()
    {
        var result = await _sut.SearchAsync(new DeviceSearchRequest { Name = "不存在" }, Ct);

        result.ShouldBeEmpty();
        await _homeAssistant.DidNotReceive().GetStatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchAsync_SoftDeletedDevice_IsExcluded()
    {
        var deleted = await SeedAsync("舊感測器", "Sensor", "客廳");
        await SeedAsync("新感測器", "Sensor", "客廳");
        await _sut.DeleteAsync(deleted.DeviceId, Ct);

        var result = await _sut.SearchAsync(new DeviceSearchRequest(), Ct);

        result.ShouldHaveSingleItem().DeviceName.ShouldBe("新感測器");
    }

    // ---------- CreateAsync ----------

    [Fact]
    public async Task CreateAsync_ValidRequest_TrimsInputAndAssignsId()
    {
        var created = await _sut.CreateAsync(new CreateDeviceRequest
        {
            Name = "  客廳 PM2.5  ",
            Type = " Sensor ",
            Room = " 客廳 ",
            HaEntityIds = ["sensor.pm25", " sensor.pm25 ", ""]
        }, Ct);

        created.DeviceId.ShouldBeGreaterThan(0);
        created.DeviceName.ShouldBe("客廳 PM2.5");
        created.Type.ShouldBe("Sensor");
        created.Room.ShouldBe("客廳");
        created.Status.ShouldBe(DeviceStatus.Unknown);

        var stored = await _repository.GetByIdAsync(created.DeviceId, Ct);
        stored.ShouldNotBeNull().HaEntityIds.ShouldBe(new[] { "sensor.pm25" });
    }

    [Fact]
    public async Task CreateAsync_SameNameInSameRoom_ThrowsConflict()
    {
        await SeedAsync("溫濕度", "Sensor", "客廳");

        var ex = await Should.ThrowAsync<DeviceNameConflictException>(() => _sut.CreateAsync(new CreateDeviceRequest { Name = "溫濕度", Type = "Sensor", Room = "客廳" }, Ct));
        ex.Room.ShouldBe("客廳");
    }

    [Fact]
    public async Task CreateAsync_SameNameDifferentCase_ThrowsConflict()
    {
        await SeedAsync("Switch A", "Switch", "主臥");

        await Should.ThrowAsync<DeviceNameConflictException>(() => _sut.CreateAsync(new CreateDeviceRequest { Name = "switch a", Type = "Switch", Room = "主臥" }, Ct));
    }

    [Fact]
    public async Task CreateAsync_SameNameInDifferentRoom_Succeeds()
    {
        await SeedAsync("溫濕度", "Sensor", "客廳");

        var created = await _sut.CreateAsync(new CreateDeviceRequest { Name = "溫濕度", Type = "Sensor", Room = "主臥" }, Ct);

        created.Room.ShouldBe("主臥");
    }

    [Fact]
    public async Task CreateAsync_NameOfSoftDeletedDevice_CanBeReused()
    {
        var old = await SeedAsync("溫濕度", "Sensor", "客廳");
        await _sut.DeleteAsync(old.DeviceId, Ct);

        var created = await _sut.CreateAsync(new CreateDeviceRequest { Name = "溫濕度", Type = "Sensor", Room = "客廳" }, Ct);

        created.DeviceId.ShouldNotBe(old.DeviceId);
    }

    [Theory]
    [InlineData("", "Sensor")]
    [InlineData("   ", "Sensor")]
    [InlineData("溫濕度", "")]
    public async Task CreateAsync_MissingRequiredField_ThrowsArgumentException(string name, string type)
    {
        await Should.ThrowAsync<ArgumentException>(() => _sut.CreateAsync(new CreateDeviceRequest { Name = name, Type = type }, Ct));
    }

    // ---------- DeleteAsync ----------

    [Fact]
    public async Task DeleteAsync_ExistingDevice_MarksAsDeletedAndReturnsTrue()
    {
        var device = await SeedAsync("主臥開關", "Switch", "主臥");

        var deleted = await _sut.DeleteAsync(device.DeviceId, Ct);

        deleted.ShouldBeTrue();
        var stored = await _repository.GetByIdAsync(device.DeviceId, Ct);
        stored.ShouldNotBeNull().IsDeleted.ShouldBeTrue(); // 軟刪除：資料仍在
    }

    [Fact]
    public async Task DeleteAsync_NotFound_ReturnsFalse()
    {
        (await _sut.DeleteAsync(999, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task DeleteAsync_AlreadyDeleted_ReturnsFalseWithoutUpdating()
    {
        var repository = Substitute.For<IDeviceRepository>();
        repository.GetByIdAsync(1, Arg.Any<CancellationToken>())
            .Returns(new Device { Id = 1, Name = "x", Type = "Sensor", IsDeleted = true });
        var sut = new DeviceService(repository, _homeAssistant, NullLogger<DeviceService>.Instance);

        var deleted = await sut.DeleteAsync(1, Ct);

        deleted.ShouldBeFalse();
        await repository.DidNotReceive().UpdateAsync(Arg.Any<Device>(), Arg.Any<CancellationToken>());
    }

    // ---------- helpers ----------

    private Task<DeviceViewModel> SeedAsync(string name, string type, string room, params string[] entityIds) =>
        _sut.CreateAsync(new CreateDeviceRequest
        {
            Name = name,
            Type = type,
            Room = room,
            HaEntityIds = entityIds.ToList()
        }, Ct);

    private void GivenHaStates(params (string EntityId, string State)[] states)
    {
        IReadOnlyList<HaEntityState> list = states
            .Select(s => new HaEntityState { EntityId = s.EntityId, State = s.State })
            .ToList();
        _homeAssistant.GetStatesAsync(Arg.Any<CancellationToken>()).Returns(list);
    }
}
