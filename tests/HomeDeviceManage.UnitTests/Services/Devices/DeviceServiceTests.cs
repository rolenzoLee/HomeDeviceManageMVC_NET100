using System.Text.Json;
using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using HomeDeviceManage.UnitTests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;

namespace HomeDeviceManage.UnitTests.Services.Devices;

public class DeviceServiceTests
{
    private const int LivingRoom = FakeRoomRepository.LivingRoomId;
    private const int Bedroom = FakeRoomRepository.BedroomId;
    private const string Operator = "owner@example.com";

    private readonly FakeRoomRepository _rooms = new();
    private readonly FakeDeviceRepository _repository;
    private readonly IHomeAssistantClient _homeAssistant = Substitute.For<IHomeAssistantClient>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly DeviceService _sut;

    public DeviceServiceTests()
    {
        _repository = new FakeDeviceRepository(_rooms);
        GivenHaStates();
        _currentUser.Email.Returns(Operator);
        _sut = new DeviceService(_repository, _rooms, _homeAssistant, _currentUser, NullLogger<DeviceService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- SearchAsync ----------

    [Fact]
    public async Task SearchAsync_NoFilter_ReturnsAllActiveDevices()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var result = await _sut.SearchAsync(new DeviceQuery(), Ct);

        result.Count.ShouldBe(2);
    }

    [Fact]
    public async Task SearchAsync_NameFilter_MatchesPartialCaseInsensitive()
    {
        await SeedAsync("Living Room PM2.5", DeviceType.Pm25Sensor, LivingRoom);
        await SeedAsync("Bedroom Switch", DeviceType.SmartSwitch, Bedroom);

        var result = await _sut.SearchAsync(new DeviceQuery { Name = " living " }, Ct);

        result.ShouldHaveSingleItem().Name.ShouldBe("Living Room PM2.5");
    }

    [Fact]
    public async Task SearchAsync_TypeFilter_ReturnsOnlyThatType()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var result = await _sut.SearchAsync(new DeviceQuery { Type = DeviceType.SmartSwitch }, Ct);

        result.ShouldHaveSingleItem().Name.ShouldBe("主臥開關");
    }

    [Fact]
    public async Task SearchAsync_FloorFilter_ReturnsOnlyDevicesOnThatFloor()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom); // 1F
        await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom); // 2F

        var result = await _sut.SearchAsync(new DeviceQuery { FloorId = 2 }, Ct);

        var device = result.ShouldHaveSingleItem();
        device.Name.ShouldBe("主臥開關");
        device.FloorName.ShouldBe("2F");
        device.RoomName.ShouldBe("房間A");
    }

    [Fact]
    public async Task SearchAsync_StatusFilter_ReturnsOnlyMatchingStatus()
    {
        await SeedHaAsync("客廳溫濕度", LivingRoom, "sensor.living_temp");
        await SeedHaAsync("主臥開關", Bedroom, "switch.bedroom");
        GivenHaStates(("sensor.living_temp", "24.5"), ("switch.bedroom", "unavailable"));

        var result = await _sut.SearchAsync(new DeviceQuery { Status = ConnectionStatus.Offline }, Ct);

        var device = result.ShouldHaveSingleItem();
        device.Name.ShouldBe("主臥開關");
        device.Status.ShouldBe(ConnectionStatus.Offline);
    }

    [Fact]
    public async Task SearchAsync_InvalidStatusFilter_ReturnsEmpty()
    {
        await SeedAsync("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);

        var result = await _sut.SearchAsync(new DeviceQuery { Status = (ConnectionStatus)99 }, Ct);

        result.ShouldBeEmpty();
    }

    [Fact]
    public async Task SearchAsync_HaReturnsStates_MapsStatusPerDevice()
    {
        await SeedHaAsync("客廳溫濕度", LivingRoom, "sensor.living_temp", "sensor.living_humidity");
        GivenHaStates(("sensor.living_temp", "24.5"), ("sensor.living_humidity", "60"));

        var result = await _sut.SearchAsync(new DeviceQuery(), Ct);

        result.ShouldHaveSingleItem().Status.ShouldBe(ConnectionStatus.Online);
    }

    [Fact]
    public async Task SearchAsync_HaUnavailable_ReturnsDevicesWithStoredStatus()
    {
        await SeedHaAsync("客廳溫濕度", LivingRoom, "sensor.living_temp");
        _homeAssistant.GetStatesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HomeAssistantUnavailableException("down"));

        var result = await _sut.SearchAsync(new DeviceQuery(), Ct);

        // 新設備在資料庫中的狀態是 Unknown
        result.ShouldHaveSingleItem().Status.ShouldBe(ConnectionStatus.Unknown);
    }

    [Fact]
    public async Task SearchAsync_NoDeviceMatched_DoesNotCallHomeAssistant()
    {
        var result = await _sut.SearchAsync(new DeviceQuery { Name = "不存在" }, Ct);

        result.ShouldBeEmpty();
        await _homeAssistant.DidNotReceive().GetStatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchAsync_OnlyManualDevices_DoesNotCallHomeAssistant()
    {
        await SeedAsync("路由器", DeviceType.Router, LivingRoom);

        var result = await _sut.SearchAsync(new DeviceQuery(), Ct);

        result.ShouldHaveSingleItem().Status.ShouldBe(ConnectionStatus.Unknown);
        await _homeAssistant.DidNotReceive().GetStatesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchAsync_SoftDeletedDevice_IsExcluded()
    {
        var deletedId = await SeedAsync("舊感測器", DeviceType.TempHumiditySensor, LivingRoom);
        await SeedAsync("新感測器", DeviceType.TempHumiditySensor, LivingRoom);
        await _sut.DeleteAsync(deletedId, Ct);

        var result = await _sut.SearchAsync(new DeviceQuery(), Ct);

        result.ShouldHaveSingleItem().Name.ShouldBe("新感測器");
    }

    // ---------- CreateAsync ----------

    [Fact]
    public async Task CreateAsync_ValidRequest_TrimsInputAndAssignsId()
    {
        var result = await _sut.CreateAsync(new DeviceInput
        {
            Name = "  客廳 PM2.5  ",
            Type = DeviceType.Pm25Sensor,
            RoomId = LivingRoom,
            Source = DeviceSource.HomeAssistant,
            HaEntities =
            [
                new() { EntityId = "sensor.pm25", Role = HaEntityRole.Pm25 },
                new() { EntityId = " SENSOR.PM25 ", Role = HaEntityRole.Pm25 }, // 重複（不分大小寫）
                new() { EntityId = "", Role = HaEntityRole.Pm25 } // 空白列
            ]
        }, Ct);

        result.Succeeded.ShouldBeTrue();
        result.Value.ShouldBeGreaterThan(0);

        var stored = _repository.Devices.ShouldHaveSingleItem();
        stored.Name.ShouldBe("客廳 PM2.5");
        stored.HaEntities.Select(e => e.EntityId).ShouldBe(["sensor.pm25"]);
    }

    [Fact]
    public async Task CreateAsync_NewDevice_StatusIsUnknown()
    {
        var id = await SeedAsync("路由器", DeviceType.Router, LivingRoom);

        _repository.Devices.Single(d => d.Id == id).ConnectionStatus.ShouldBe(ConnectionStatus.Unknown);
    }

    [Fact]
    public async Task CreateAsync_Success_WritesCreateLogInSameSave()
    {
        await SeedAsync("路由器", DeviceType.Router, LivingRoom);

        _repository.SaveCount.ShouldBe(1);
        var log = _repository.Logs.ShouldHaveSingleItem();
        log.Action.ShouldBe(LogAction.Create);
        log.UserEmail.ShouldBe(Operator);
        log.OldValue.ShouldBeNull();
        ReadJson(log.NewValue)["Name"].ShouldBe("路由器");
    }

    [Fact]
    public async Task CreateAsync_SameNameInSameRoom_ReturnsNameError()
    {
        await SeedAsync("溫濕度", DeviceType.TempHumiditySensor, LivingRoom);

        var result = await _sut.CreateAsync(Input("溫濕度", DeviceType.TempHumiditySensor, LivingRoom), Ct);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContainKey(nameof(DeviceInput.Name));
        _repository.SaveCount.ShouldBe(1); // 只有第一次 Seed 有儲存
    }

    [Fact]
    public async Task CreateAsync_SameNameDifferentCase_ReturnsNameError()
    {
        await SeedAsync("Switch A", DeviceType.SmartSwitch, Bedroom);

        var result = await _sut.CreateAsync(Input("switch a", DeviceType.SmartSwitch, Bedroom), Ct);

        result.Errors.ShouldContainKey(nameof(DeviceInput.Name));
    }

    [Fact]
    public async Task CreateAsync_SameNameInDifferentRoom_Succeeds()
    {
        await SeedAsync("溫濕度", DeviceType.TempHumiditySensor, LivingRoom);

        var result = await _sut.CreateAsync(Input("溫濕度", DeviceType.TempHumiditySensor, Bedroom), Ct);

        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task CreateAsync_NameOfSoftDeletedDevice_CanBeReused()
    {
        var oldId = await SeedAsync("溫濕度", DeviceType.TempHumiditySensor, LivingRoom);
        await _sut.DeleteAsync(oldId, Ct);

        var result = await _sut.CreateAsync(Input("溫濕度", DeviceType.TempHumiditySensor, LivingRoom), Ct);

        result.Succeeded.ShouldBeTrue();
        result.Value.ShouldNotBe(oldId);
    }

    [Theory]
    [InlineData("", DeviceType.Router, nameof(DeviceInput.Name))]
    [InlineData("   ", DeviceType.Router, nameof(DeviceInput.Name))]
    [InlineData("溫濕度", (DeviceType)99, nameof(DeviceInput.Type))]
    public async Task CreateAsync_MissingRequiredField_ReturnsFieldError(string name, DeviceType type, string field)
    {
        var result = await _sut.CreateAsync(Input(name, type, LivingRoom), Ct);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContainKey(field);
        _repository.SaveCount.ShouldBe(0);
    }

    [Fact]
    public async Task CreateAsync_NameLongerThan50_ReturnsNameError()
    {
        var result = await _sut.CreateAsync(Input(new string('a', 51), DeviceType.Router, LivingRoom), Ct);

        result.Errors[nameof(DeviceInput.Name)].ShouldContain("50");
    }

    [Fact]
    public async Task CreateAsync_NameExactly50_Succeeds()
    {
        var result = await _sut.CreateAsync(Input(new string('a', 50), DeviceType.Router, LivingRoom), Ct);

        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task CreateAsync_RoomDoesNotExist_ReturnsRoomError()
    {
        var result = await _sut.CreateAsync(Input("路由器", DeviceType.Router, roomId: 999), Ct);

        result.Errors.ShouldContainKey(nameof(DeviceInput.RoomId));
    }

    [Fact]
    public async Task CreateAsync_RoomNotSelected_ReturnsRoomError()
    {
        var result = await _sut.CreateAsync(new DeviceInput { Name = "路由器", Type = DeviceType.Router }, Ct);

        result.Errors.ShouldContainKey(nameof(DeviceInput.RoomId));
    }

    [Fact]
    public async Task CreateAsync_HomeAssistantSourceWithoutEntity_ReturnsHaEntitiesError()
    {
        var input = Input("客廳溫濕度", DeviceType.TempHumiditySensor, LivingRoom);
        input.Source = DeviceSource.HomeAssistant;
        input.HaEntities = [new() { EntityId = "  " }];

        var result = await _sut.CreateAsync(input, Ct);

        result.Errors.ShouldContainKey(nameof(DeviceInput.HaEntities));
    }

    [Fact]
    public async Task CreateAsync_EntityIdUsedByAnotherDevice_ReturnsHaEntitiesError()
    {
        await SeedHaAsync("客廳溫濕度", LivingRoom, "sensor.living_temp");

        var result = await _sut.CreateAsync(HaInput("另一台", Bedroom, "sensor.living_temp"), Ct);

        result.Errors[nameof(DeviceInput.HaEntities)].ShouldContain("sensor.living_temp");
    }

    [Theory]
    [InlineData("192.168.1")]
    [InlineData("999.1.1.1")]
    [InlineData("abc")]
    public async Task CreateAsync_InvalidIp_ReturnsIpError(string ip)
    {
        var input = Input("路由器", DeviceType.Router, LivingRoom);
        input.IpAddress = ip;

        var result = await _sut.CreateAsync(input, Ct);

        result.Errors.ShouldContainKey(nameof(DeviceInput.IpAddress));
    }

    [Fact]
    public async Task CreateAsync_ValidIpAndMac_AreNormalized()
    {
        var input = Input("路由器", DeviceType.Router, LivingRoom);
        input.IpAddress = " 192.168.1.1 ";
        input.MacAddress = "aa-bb-cc-dd-ee-ff";

        var result = await _sut.CreateAsync(input, Ct);

        result.Succeeded.ShouldBeTrue();
        var stored = _repository.Devices.Single();
        stored.IpAddress.ShouldBe("192.168.1.1");
        stored.MacAddress.ShouldBe("AA:BB:CC:DD:EE:FF");
    }

    [Fact]
    public async Task CreateAsync_DatabaseUniqueViolation_ReturnsNameErrorInsteadOfThrowing()
    {
        // 模擬「檢查通過後，有人同時新增了同名設備」由資料庫唯一索引擋下
        _repository.ThrowOnNextSave = new UniqueConstraintException(UniqueConstraint.DeviceNameInRoom);

        var result = await _sut.CreateAsync(Input("路由器", DeviceType.Router, LivingRoom), Ct);

        result.Succeeded.ShouldBeFalse();
        result.Errors[nameof(DeviceInput.Name)].ShouldBe(DeviceService.DuplicateNameMessage);
    }

    // ---------- UpdateAsync ----------

    [Fact]
    public async Task UpdateAsync_ChangedFields_LogsOnlyChangedFields()
    {
        var id = await SeedAsync("路由器", DeviceType.Router, LivingRoom);
        var input = Input("主路由器", DeviceType.Router, LivingRoom);

        var result = await _sut.UpdateAsync(id, input, Ct);

        result.Succeeded.ShouldBeTrue();
        var log = _repository.Logs.Last();
        log.Action.ShouldBe(LogAction.Update);
        log.UserEmail.ShouldBe(Operator);
        log.DeviceId.ShouldBe(id);
        var oldValues = ReadJson(log.OldValue);
        var newValues = ReadJson(log.NewValue);
        oldValues.Keys.ShouldBe(["Name"]);
        oldValues["Name"].ShouldBe("路由器");
        newValues["Name"].ShouldBe("主路由器");
    }

    [Fact]
    public async Task UpdateAsync_NothingChanged_DoesNotSaveOrLog()
    {
        var id = await SeedAsync("路由器", DeviceType.Router, LivingRoom);

        var result = await _sut.UpdateAsync(id, Input("路由器", DeviceType.Router, LivingRoom), Ct);

        result.Succeeded.ShouldBeTrue();
        _repository.SaveCount.ShouldBe(1);
        _repository.Logs.Count.ShouldBe(1); // 只有 Create
    }

    [Fact]
    public async Task UpdateAsync_KeepOwnName_IsNotDuplicate()
    {
        var id = await SeedAsync("路由器", DeviceType.Router, LivingRoom);

        var result = await _sut.UpdateAsync(id, Input("路由器", DeviceType.NetworkSwitch, LivingRoom), Ct);

        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateAsync_RenameToExistingNameInRoom_ReturnsNameError()
    {
        await SeedAsync("路由器", DeviceType.Router, LivingRoom);
        var id = await SeedAsync("交換器", DeviceType.NetworkSwitch, LivingRoom);

        var result = await _sut.UpdateAsync(id, Input("路由器", DeviceType.NetworkSwitch, LivingRoom), Ct);

        result.Errors.ShouldContainKey(nameof(DeviceInput.Name));
    }

    [Fact]
    public async Task UpdateAsync_ReplaceHaEntities_KeepsMatchingAndRemovesOthers()
    {
        var id = await SeedHaAsync("客廳溫濕度", LivingRoom, "sensor.living_temp", "sensor.old_humidity");

        var result = await _sut.UpdateAsync(id, HaInput("客廳溫濕度", LivingRoom, "sensor.living_temp", "sensor.living_humidity"), Ct);

        result.Succeeded.ShouldBeTrue();
        _repository.Devices.Single().HaEntities.Select(e => e.EntityId)
            .ShouldBe(["sensor.living_temp", "sensor.living_humidity"], ignoreOrder: true);
        ReadJson(_repository.Logs.Last().NewValue).Keys.ShouldBe(["HaEntities"]);
    }

    [Fact]
    public async Task UpdateAsync_NotFound_ReturnsNotFound()
    {
        var result = await _sut.UpdateAsync(999, Input("x", DeviceType.Router, LivingRoom), Ct);

        result.NotFound.ShouldBeTrue();
    }

    // ---------- DeleteAsync ----------

    [Fact]
    public async Task DeleteAsync_ExistingDevice_MarksAsDeletedAndSucceeds()
    {
        var id = await SeedAsync("主臥開關", DeviceType.SmartSwitch, Bedroom);

        var result = await _sut.DeleteAsync(id, Ct);

        result.Succeeded.ShouldBeTrue();
        var stored = _repository.Devices.Single(d => d.Id == id);
        stored.IsDeleted.ShouldBeTrue(); // 軟刪除：資料仍在
    }

    [Fact]
    public async Task DeleteAsync_ExistingDevice_WritesDeleteLogWithSnapshot()
    {
        var id = await SeedHaAsync("主臥開關", Bedroom, "switch.bedroom");

        await _sut.DeleteAsync(id, Ct);

        var log = _repository.Logs.Last();
        log.Action.ShouldBe(LogAction.Delete);
        log.UserEmail.ShouldBe(Operator);
        ReadJson(log.OldValue)["HaEntities"].ShouldBe("switch.bedroom (Switch)");
    }

    [Fact]
    public async Task DeleteAsync_ReleasesEntityIdsForNewDevice()
    {
        var id = await SeedHaAsync("主臥開關", Bedroom, "switch.bedroom");
        await _sut.DeleteAsync(id, Ct);

        var result = await _sut.CreateAsync(HaInput("新開關", Bedroom, "switch.bedroom"), Ct);

        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task DeleteAsync_NotFound_ReturnsNotFound()
    {
        (await _sut.DeleteAsync(999, Ct)).NotFound.ShouldBeTrue();
    }

    [Fact]
    public async Task DeleteAsync_AlreadyDeleted_ReturnsNotFoundWithoutSaving()
    {
        // 已軟刪除的設備會被 Repository 的全域篩選擋掉，查詢回傳 null
        var repository = Substitute.For<IDeviceRepository>();
        repository.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns((Device?)null);
        var sut = new DeviceService(repository, _rooms, _homeAssistant, _currentUser, NullLogger<DeviceService>.Instance);

        var result = await sut.DeleteAsync(1, Ct);

        result.NotFound.ShouldBeTrue();
        await repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- GetByIdAsync / GetRoomOptionsAsync ----------

    [Fact]
    public async Task GetByIdAsync_Existing_ReturnsDetailsWithLocation()
    {
        var id = await SeedHaAsync("客廳溫濕度", LivingRoom, "sensor.living_temp");
        GivenHaStates(("sensor.living_temp", "24.5"));

        var result = await _sut.GetByIdAsync(id, Ct);

        result.Succeeded.ShouldBeTrue();
        result.Value!.FloorName.ShouldBe("1F");
        result.Value.RoomName.ShouldBe("客廳");
        result.Value.Status.ShouldBe(ConnectionStatus.Online);
        result.Value.HaEntities.ShouldHaveSingleItem().EntityId.ShouldBe("sensor.living_temp");
        result.Value.RecentLogs.ShouldHaveSingleItem().UserEmail.ShouldBe(Operator);
    }

    [Fact]
    public async Task GetByIdAsync_NotFound_ReturnsNotFound()
    {
        (await _sut.GetByIdAsync(999, Ct)).NotFound.ShouldBeTrue();
    }

    [Fact]
    public async Task GetRoomOptionsAsync_ReturnsRoomsWithFloorNames()
    {
        var rooms = await _sut.GetRoomOptionsAsync(Ct);

        rooms.Count.ShouldBe(3);
        rooms[0].ShouldBe(new RoomOptionDto(LivingRoom, "客廳", 1, "1F"));
    }

    // ---------- helpers ----------

    private static DeviceInput Input(string name, DeviceType type, int roomId) => new()
    {
        Name = name,
        Type = type,
        RoomId = roomId,
        Source = DeviceSource.Manual
    };

    private static DeviceInput HaInput(string name, int roomId, params string[] entityIds) => new()
    {
        Name = name,
        Type = DeviceType.TempHumiditySensor,
        RoomId = roomId,
        Source = DeviceSource.HomeAssistant,
        HaEntities = entityIds
            .Select(id => new HaEntityInput { EntityId = id, Role = id.StartsWith("switch") ? HaEntityRole.Switch : HaEntityRole.Temperature })
            .ToList()
    };

    private async Task<int> SeedAsync(string name, DeviceType type, int roomId)
    {
        var result = await _sut.CreateAsync(Input(name, type, roomId), Ct);
        result.Succeeded.ShouldBeTrue();
        return result.Value;
    }

    private async Task<int> SeedHaAsync(string name, int roomId, params string[] entityIds)
    {
        var result = await _sut.CreateAsync(HaInput(name, roomId, entityIds), Ct);
        result.Succeeded.ShouldBeTrue();
        return result.Value;
    }

    private void GivenHaStates(params (string EntityId, string State)[] states)
    {
        IReadOnlyList<HaEntityState> list = states
            .Select(s => new HaEntityState { EntityId = s.EntityId, State = s.State })
            .ToList();
        _homeAssistant.GetStatesAsync(Arg.Any<CancellationToken>()).Returns(list);
    }

    private static Dictionary<string, string?> ReadJson(string? json) =>
        JsonSerializer.Deserialize<Dictionary<string, string?>>(json.ShouldNotBeNull())!;
}
