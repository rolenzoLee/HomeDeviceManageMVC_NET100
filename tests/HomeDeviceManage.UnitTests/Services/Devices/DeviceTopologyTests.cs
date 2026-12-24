using HomeDevice.Core.Dtos;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using HomeDeviceManage.UnitTests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeDeviceManage.UnitTests.Services.Devices;

/// <summary>網路拓樸相關規則：上游設備、LAN 設定、預設閘道推導、刪除限制</summary>
public class DeviceTopologyTests
{
    private const int LivingRoom = FakeRoomRepository.LivingRoomId;

    private readonly FakeDeviceRepository _repository;
    private readonly DeviceService _sut;

    public DeviceTopologyTests()
    {
        var rooms = new FakeRoomRepository();
        _repository = new FakeDeviceRepository(rooms);
        var homeAssistant = Substitute.For<IHomeAssistantClient>();
        homeAssistant.GetStatesAsync(Arg.Any<CancellationToken>()).Returns(Array.Empty<HaEntityState>());
        _sut = new DeviceService(_repository, rooms, homeAssistant, Substitute.For<ICurrentUser>(), NullLogger<DeviceService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- 上游設備 ----------

    [Fact]
    public async Task CreateAsync_WithParent_DetailsShowParentPortAndDerivedGateway()
    {
        var modemId = await CreateModemAsync();

        var pcId = await CreateOkAsync(Input("書房電腦", DeviceType.PC) with
        {
            ParentDeviceId = modemId, UplinkPort = " 2 ", IpAddress = "192.168.213.34"
        });

        var details = (await _sut.GetByIdAsync(pcId, Ct)).Value!;
        details.ParentDeviceName.ShouldBe("數據機");
        details.UplinkPort.ShouldBe("2");
        details.DefaultGateway.ShouldBe("192.168.213.1");
        details.IpOutsideUplinkSubnet.ShouldBeFalse();
    }

    [Fact]
    public async Task GetByIdAsync_BehindTwoSwitches_GatewayComesFromNearestRouter()
    {
        // 數據機 → switch 1 → switch 2 → 電腦：交換器沒有網段，閘道要往上找到數據機
        var modemId = await CreateModemAsync();
        var switch1 = await CreateOkAsync(Input("switch 1", DeviceType.NetworkSwitch) with { ParentDeviceId = modemId });
        var switch2 = await CreateOkAsync(Input("switch 2", DeviceType.NetworkSwitch) with { ParentDeviceId = switch1 });
        var pcId = await CreateOkAsync(Input("三樓電腦", DeviceType.PC) with
        {
            ParentDeviceId = switch2, IpAddress = "192.168.100.2"
        });

        var details = (await _sut.GetByIdAsync(pcId, Ct)).Value!;

        details.ParentDeviceName.ShouldBe("switch 2");
        details.DefaultGateway.ShouldBe("192.168.213.1");
        details.IpOutsideUplinkSubnet.ShouldBeTrue(); // .100.2 不在 192.168.213.0/24
    }

    [Fact]
    public async Task GetByIdAsync_ParentRouterWithoutLan_GatewayUnknown()
    {
        var routerId = await CreateOkAsync(Input("1F 路由器", DeviceType.Router));
        var pcId = await CreateOkAsync(Input("書房電腦", DeviceType.PC) with { ParentDeviceId = routerId });

        (await _sut.GetByIdAsync(pcId, Ct)).Value!.DefaultGateway.ShouldBeNull();
    }

    [Fact]
    public async Task GetByIdAsync_IpOutsideParentLan_FlagsWarning()
    {
        var modemId = await CreateModemAsync();
        var pcId = await CreateOkAsync(Input("書房電腦", DeviceType.PC) with
        {
            ParentDeviceId = modemId, IpAddress = "192.168.100.2"
        });

        (await _sut.GetByIdAsync(pcId, Ct)).Value!.IpOutsideUplinkSubnet.ShouldBeTrue();
    }

    [Fact]
    public async Task CreateAsync_NoParent_IgnoresUplinkPort()
    {
        var id = await CreateOkAsync(Input("書房電腦", DeviceType.PC) with { UplinkPort = "2" });

        _repository.Devices.Single(d => d.Id == id).UplinkPort.ShouldBeNull();
    }

    [Fact]
    public async Task CreateAsync_ParentNotFound_ReturnsError()
    {
        var result = await _sut.CreateAsync(Input("書房電腦", DeviceType.PC) with { ParentDeviceId = 999 }, Ct);

        result.Errors[DeviceService.ParentField].ShouldBe("上游設備不存在");
    }

    [Fact]
    public async Task CreateAsync_ParentIsNotNetworkDevice_ReturnsError()
    {
        var pcId = await CreateOkAsync(Input("書房電腦", DeviceType.PC));

        var result = await _sut.CreateAsync(Input("另一台電腦", DeviceType.PC) with { ParentDeviceId = pcId }, Ct);

        result.Errors[DeviceService.ParentField].ShouldContain("必須是數據機、路由器或網路交換器");
    }

    [Fact]
    public async Task UpdateAsync_ParentIsSelf_ReturnsError()
    {
        var modemId = await CreateModemAsync();

        var result = await _sut.UpdateAsync(modemId, ModemInput() with { ParentDeviceId = modemId }, Ct);

        result.Errors[DeviceService.ParentField].ShouldBe("設備不能接在自己下面");
    }

    [Fact]
    public async Task UpdateAsync_ParentIsOwnDescendant_ReturnsCycleError()
    {
        var modemId = await CreateModemAsync();
        var routerId = await CreateOkAsync(Input("2F 路由器", DeviceType.Router) with { ParentDeviceId = modemId });
        var switchId = await CreateOkAsync(Input("交換器", DeviceType.NetworkSwitch) with { ParentDeviceId = routerId });

        // 把數據機改接到它自己的孫子（交換器）底下 → 數據機 → 路由器 → 交換器 → 數據機，形成環
        var result = await _sut.UpdateAsync(modemId, ModemInput() with { ParentDeviceId = switchId }, Ct);

        result.Errors[DeviceService.ParentField].ShouldContain("迴圈");
    }

    [Fact]
    public async Task GetUplinkOptionsAsync_ReturnsOnlyNetworkDevicesExceptSelf()
    {
        var modemId = await CreateModemAsync();
        var routerId = await CreateOkAsync(Input("2F 路由器", DeviceType.Router));
        await CreateOkAsync(Input("書房電腦", DeviceType.PC));

        var options = await _sut.GetUplinkOptionsAsync(excludeId: routerId, Ct);

        options.ShouldHaveSingleItem().Id.ShouldBe(modemId);
    }

    // ---------- LAN 設定 ----------

    [Fact]
    public async Task CreateAsync_NonRouterWithLanSettings_IgnoresThem()
    {
        var id = await CreateOkAsync(Input("書房電腦", DeviceType.PC) with
        {
            LanIpAddress = "192.168.1.1", LanPrefixLength = 24
        });

        var device = _repository.Devices.Single(d => d.Id == id);
        device.LanIpAddress.ShouldBeNull();
        device.LanPrefixLength.ShouldBeNull();
    }

    [Fact]
    public async Task CreateAsync_LanIpWithoutPrefix_ReturnsError()
    {
        var result = await _sut.CreateAsync(ModemInput() with { LanPrefixLength = null }, Ct);

        result.Errors.ShouldContainKey(DeviceService.LanPrefixField);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(33)]
    public async Task CreateAsync_PrefixOutOfRange_ReturnsError(int prefix)
    {
        var result = await _sut.CreateAsync(ModemInput() with { LanPrefixLength = prefix }, Ct);

        result.Errors.ShouldContainKey(DeviceService.LanPrefixField);
    }

    [Fact]
    public async Task CreateAsync_DhcpOutsideLan_ReturnsError()
    {
        var result = await _sut.CreateAsync(ModemInput() with { DhcpRangeEnd = "192.168.1.100" }, Ct);

        result.Errors[DeviceService.DhcpEndField].ShouldBe("DHCP 結束位址不在 LAN 網段內");
    }

    [Fact]
    public async Task CreateAsync_DhcpEndBeforeStart_ReturnsError()
    {
        var result = await _sut.CreateAsync(ModemInput() with
        {
            DhcpRangeStart = "192.168.213.100", DhcpRangeEnd = "192.168.213.10"
        }, Ct);

        result.Errors[DeviceService.DhcpEndField].ShouldBe("DHCP 結束位址不能小於起始位址");
    }

    [Fact]
    public async Task CreateAsync_DhcpWithoutLanIp_ReturnsError()
    {
        var result = await _sut.CreateAsync(ModemInput() with { LanIpAddress = null }, Ct);

        result.Errors.ShouldContainKey(DeviceService.LanIpField);
    }

    // ---------- 刪除 ----------

    [Fact]
    public async Task DeleteAsync_HasChildren_ReturnsErrorAndKeepsDevice()
    {
        var modemId = await CreateModemAsync();
        await CreateOkAsync(Input("書房電腦", DeviceType.PC) with { ParentDeviceId = modemId });

        var result = await _sut.DeleteAsync(modemId, Ct);

        result.Succeeded.ShouldBeFalse();
        result.Errors[string.Empty].ShouldContain("還有 1 台設備");
        _repository.Devices.Single(d => d.Id == modemId).IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public async Task UpdateAsync_ChangeParent_IsWrittenToAuditLog()
    {
        var modemId = await CreateModemAsync();
        var routerId = await CreateOkAsync(Input("2F 路由器", DeviceType.Router) with { ParentDeviceId = modemId });
        var pcId = await CreateOkAsync(Input("書房電腦", DeviceType.PC) with { ParentDeviceId = modemId });

        await _sut.UpdateAsync(pcId, Input("書房電腦", DeviceType.PC) with { ParentDeviceId = routerId }, Ct);

        var log = _repository.Logs.Last();
        log.Action.ShouldBe(LogAction.Update);
        log.NewValue.ShouldNotBeNull().ShouldContain($"\"ParentDeviceId\":\"{routerId}\"");
    }

    // ---------- GetTopologyAsync（樹狀圖）----------

    [Fact]
    public async Task GetTopologyAsync_ChainOfSwitches_BuildsNestedTree()
    {
        var modemId = await CreateModemAsync();
        var switch1 = await CreateOkAsync(Input("switch 1", DeviceType.NetworkSwitch) with { ParentDeviceId = modemId, UplinkPort = "1" });
        var switch2 = await CreateOkAsync(Input("switch 2", DeviceType.NetworkSwitch) with { ParentDeviceId = switch1, UplinkPort = "8" });
        var pcId = await CreateOkAsync(Input("三樓電腦", DeviceType.PC) with { ParentDeviceId = switch2, UplinkPort = "3" });

        var topology = await _sut.GetTopologyAsync(Ct);

        var root = topology.Roots.ShouldHaveSingleItem();
        root.Id.ShouldBe(modemId);
        root.LanIpAddress.ShouldBe("192.168.213.1");
        root.DescendantCount.ShouldBe(3);
        var s1 = root.Children.ShouldHaveSingleItem();
        s1.Id.ShouldBe(switch1);
        s1.UplinkPort.ShouldBe("1");
        var s2 = s1.Children.ShouldHaveSingleItem();
        s2.Id.ShouldBe(switch2);
        s2.Children.ShouldHaveSingleItem().Id.ShouldBe(pcId);
        topology.Unlinked.ShouldBeEmpty();
        topology.DeviceCount.ShouldBe(4);
    }

    [Fact]
    public async Task GetTopologyAsync_Children_OrderedByPortNumberThenUnnumbered()
    {
        var modemId = await CreateModemAsync();
        await CreateOkAsync(Input("沒填埠", DeviceType.PC) with { ParentDeviceId = modemId });
        await CreateOkAsync(Input("埠10", DeviceType.PC) with { ParentDeviceId = modemId, UplinkPort = "10" });
        await CreateOkAsync(Input("埠LAN3", DeviceType.PC) with { ParentDeviceId = modemId, UplinkPort = "LAN 3" });
        await CreateOkAsync(Input("埠2", DeviceType.PC) with { ParentDeviceId = modemId, UplinkPort = "2" });

        var topology = await _sut.GetTopologyAsync(Ct);

        topology.Roots.ShouldHaveSingleItem().Children.Select(c => c.Name)
            .ShouldBe(["埠2", "埠LAN3", "埠10", "沒填埠"]);
    }

    [Fact]
    public async Task GetTopologyAsync_DeviceWithoutUplink_ListedAsUnlinkedButNetworkDeviceIsRoot()
    {
        var routerId = await CreateOkAsync(Input("孤立路由器", DeviceType.Router));
        var sensorId = await CreateOkAsync(Input("客廳溫濕度", DeviceType.TempHumiditySensor));

        var topology = await _sut.GetTopologyAsync(Ct);

        topology.Roots.ShouldHaveSingleItem().Id.ShouldBe(routerId);
        topology.Unlinked.ShouldHaveSingleItem().Id.ShouldBe(sensorId);
    }

    [Fact]
    public async Task GetTopologyAsync_NoDevices_ReturnsEmpty()
    {
        var topology = await _sut.GetTopologyAsync(Ct);

        topology.Roots.ShouldBeEmpty();
        topology.Unlinked.ShouldBeEmpty();
        topology.DeviceCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetTopologyAsync_CorruptedCycle_DoesNotLoopAndListsDevices()
    {
        // 正常流程會擋下循環；這裡直接改資料模擬資料庫異常
        var aId = await CreateOkAsync(Input("交換器A", DeviceType.NetworkSwitch));
        var bId = await CreateOkAsync(Input("交換器B", DeviceType.NetworkSwitch) with { ParentDeviceId = aId });
        _repository.Devices.Single(d => d.Id == aId).ParentDeviceId = bId;

        var topology = await _sut.GetTopologyAsync(Ct);

        topology.Roots.ShouldBeEmpty();
        topology.Unlinked.Select(d => d.Id).ShouldBe([aId, bId], ignoreOrder: true);
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData("LAN 3", 3)]
    [InlineData("port10", 10)]
    [InlineData("WAN", null)]
    [InlineData(null, null)]
    public void PortNumber_ExtractsFirstNumber(string? port, int? expected) =>
        NetworkTopologyBuilder.PortNumber(port).ShouldBe(expected);

    // ---------- helpers ----------

    private static TopologyInput Input(string name, DeviceType type) => new()
    {
        Name = name,
        Type = type,
        RoomId = LivingRoom,
        Source = DeviceSource.Manual
    };

    private static TopologyInput ModemInput() => Input("數據機", DeviceType.Modem) with
    {
        LanIpAddress = "192.168.213.1",
        LanPrefixLength = 24,
        DhcpRangeStart = "192.168.213.10",
        DhcpRangeEnd = "192.168.213.100"
    };

    private Task<int> CreateModemAsync() => CreateOkAsync(ModemInput());

    private async Task<int> CreateOkAsync(TopologyInput input)
    {
        var result = await _sut.CreateAsync(input, Ct);
        result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors.Values));
        return result.Value;
    }

    /// <summary>DeviceInput 是 class，這裡包一層 record 才能用 with 寫出精簡的測試資料</summary>
    private sealed record TopologyInput
    {
        public string? Name { get; init; }
        public DeviceType? Type { get; init; }
        public int? RoomId { get; init; }
        public DeviceSource Source { get; init; }
        public string? IpAddress { get; init; }
        public int? ParentDeviceId { get; init; }
        public string? UplinkPort { get; init; }
        public string? LanIpAddress { get; init; }
        public int? LanPrefixLength { get; init; }
        public string? DhcpRangeStart { get; init; }
        public string? DhcpRangeEnd { get; init; }

        public static implicit operator DeviceInput(TopologyInput i) => new()
        {
            Name = i.Name,
            Type = i.Type,
            RoomId = i.RoomId,
            Source = i.Source,
            IpAddress = i.IpAddress,
            ParentDeviceId = i.ParentDeviceId,
            UplinkPort = i.UplinkPort,
            LanIpAddress = i.LanIpAddress,
            LanPrefixLength = i.LanPrefixLength,
            DhcpRangeStart = i.DhcpRangeStart,
            DhcpRangeEnd = i.DhcpRangeEnd
        };
    }
}
