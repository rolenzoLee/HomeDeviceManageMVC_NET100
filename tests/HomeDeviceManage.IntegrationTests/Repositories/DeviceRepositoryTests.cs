using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Infrastructure.Data;
using HomeDevice.Infrastructure.Repositories;
using HomeDeviceManage.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeDeviceManage.IntegrationTests.Repositories;

/// <summary>
/// 對真實的 PostgreSQL（Testcontainers）驗證 EF 設定：軟刪除篩選、部分唯一索引、ILIKE 搜尋、稽核時間。
/// 每個測試使用獨立的資料庫（已套用 Migration 與 Seed）。
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DeviceRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    // Seed 的房間：1=1F 客廳、2=2F 書房、3=2F 房間A、6=3F 房間A
    private const int LivingRoom = 1;
    private const int Study = 2;
    private const int Room2FA = 3;
    private const int Room3FA = 6;

    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private string _connectionString = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateMigratedDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---------- Seed ----------

    [Fact]
    public async Task Migration_SeedsHomeFloorsAndRooms()
    {
        await using var db = NewContext();
        var rooms = await new RoomRepository(db).GetAllAsync(Ct);

        (await db.Floors.CountAsync(Ct)).ShouldBe(3);
        rooms.Count.ShouldBe(9);
        rooms.Select(r => $"{r.Floor.Name} {r.Name}").ShouldBe(
        [
            "1F 客廳",
            "2F 房間A", "2F 房間B", "2F 房間C", "2F 書房",
            "3F 小客廳", "3F 房間A", "3F 房間B", "3F 房間C"
        ]);
    }

    // ---------- 軟刪除 ----------

    [Fact]
    public async Task SoftDeletedDevice_IsHiddenFromSearchAndGetById()
    {
        var deletedId = await AddDeviceAsync("舊感測器", LivingRoom);
        await AddDeviceAsync("新感測器", LivingRoom);
        await using (var db = NewContext())
        {
            var device = await db.Devices.SingleAsync(d => d.Id == deletedId, Ct);
            device.IsDeleted = true;
            await db.SaveChangesAsync(Ct);
        }

        await using var context = NewContext();
        var repository = new DeviceRepository(context);

        (await repository.SearchAsync(new DeviceQuery(), Ct)).ShouldHaveSingleItem().Name.ShouldBe("新感測器");
        (await repository.GetByIdAsync(deletedId, Ct)).ShouldBeNull();
        // 資料列仍在資料庫中
        (await context.Devices.IgnoreQueryFilters().CountAsync(Ct)).ShouldBe(2);
    }

    // ---------- 同房間名稱唯一（部分索引） ----------

    [Fact]
    public async Task SaveChanges_DuplicateNameInSameRoomDifferentCase_ThrowsUniqueConstraint()
    {
        await AddDeviceAsync("Main Router", LivingRoom);

        await using var db = NewContext();
        var repository = new DeviceRepository(db);
        repository.Add(NewDevice("main router", LivingRoom));

        var ex = await Should.ThrowAsync<UniqueConstraintException>(() => repository.SaveChangesAsync(Ct));
        ex.Constraint.ShouldBe(UniqueConstraint.DeviceNameInRoom);
    }

    [Fact]
    public async Task SaveChanges_SameNameInDifferentRoom_Succeeds()
    {
        await AddDeviceAsync("溫濕度", Room2FA);

        await Should.NotThrowAsync(() => AddDeviceAsync("溫濕度", Room3FA));
    }

    [Fact]
    public async Task SaveChanges_NameOfSoftDeletedDevice_CanBeReused()
    {
        var oldId = await AddDeviceAsync("溫濕度", LivingRoom);
        await using (var db = NewContext())
        {
            (await db.Devices.SingleAsync(d => d.Id == oldId, Ct)).IsDeleted = true;
            await db.SaveChangesAsync(Ct);
        }

        await Should.NotThrowAsync(() => AddDeviceAsync("溫濕度", LivingRoom));
    }

    [Fact]
    public async Task NameExistsInRoom_IsCaseInsensitiveAndHonoursExcludeId()
    {
        var id = await AddDeviceAsync("Main Router", LivingRoom);
        await using var db = NewContext();
        var repository = new DeviceRepository(db);

        (await repository.NameExistsInRoomAsync(LivingRoom, "MAIN ROUTER", cancellationToken: Ct)).ShouldBeTrue();
        (await repository.NameExistsInRoomAsync(Study, "Main Router", cancellationToken: Ct)).ShouldBeFalse();
        (await repository.NameExistsInRoomAsync(LivingRoom, "Main Router", excludeId: id, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task SaveChanges_EntityIdUsedTwice_ThrowsUniqueConstraint()
    {
        await AddDeviceAsync("客廳溫度", LivingRoom, "sensor.living_temp");

        await using var db = NewContext();
        var repository = new DeviceRepository(db);
        var device = NewDevice("書房溫度", Study);
        device.HaEntities.Add(new HaEntity { EntityId = "sensor.living_temp", Role = HaEntityRole.Temperature });
        repository.Add(device);

        var ex = await Should.ThrowAsync<UniqueConstraintException>(() => repository.SaveChangesAsync(Ct));
        ex.Constraint.ShouldBe(UniqueConstraint.HaEntityId);
    }

    // ---------- 搜尋 ----------

    [Fact]
    public async Task Search_Name_IsCaseInsensitivePartialMatch()
    {
        await AddDeviceAsync("Main Router", LivingRoom);
        await AddDeviceAsync("客廳 PM2.5", LivingRoom);

        var result = await SearchAsync(new DeviceQuery { Name = "ROUT" });

        result.ShouldHaveSingleItem().Name.ShouldBe("Main Router");
    }

    [Theory]
    [InlineData("%", "100% 濕度")]
    [InlineData("_", "sensor_a")]
    public async Task Search_LikeWildcardsInInput_AreMatchedLiterally(string keyword, string expected)
    {
        await AddDeviceAsync("100% 濕度", LivingRoom);
        await AddDeviceAsync("sensor_a", LivingRoom);
        await AddDeviceAsync("plain", LivingRoom);

        var result = await SearchAsync(new DeviceQuery { Name = keyword });

        result.ShouldHaveSingleItem().Name.ShouldBe(expected);
    }

    [Fact]
    public async Task Search_CombinedFilters_AreAnded()
    {
        await AddDeviceAsync("路由器", LivingRoom, type: DeviceType.Router);
        await AddDeviceAsync("書房路由器", Study, type: DeviceType.Router);
        await AddDeviceAsync("書房開關", Study, type: DeviceType.SmartSwitch);

        var result = await SearchAsync(new DeviceQuery { Type = DeviceType.Router, FloorId = 2 });

        result.ShouldHaveSingleItem().Name.ShouldBe("書房路由器");
    }

    [Fact]
    public async Task Search_StatusAndRoomFilters_Work()
    {
        await AddDeviceAsync("在線的", Study, status: ConnectionStatus.Online);
        await AddDeviceAsync("離線的", Study, status: ConnectionStatus.Offline);
        await AddDeviceAsync("別的房間", LivingRoom, status: ConnectionStatus.Online);

        var result = await SearchAsync(new DeviceQuery { Status = ConnectionStatus.Online, RoomId = Study });

        result.ShouldHaveSingleItem().Name.ShouldBe("在線的");
    }

    [Fact]
    public async Task Search_OrdersByFloorThenRoomThenName_AndIncludesLocation()
    {
        await AddDeviceAsync("B", Room3FA);
        await AddDeviceAsync("Z", LivingRoom);
        await AddDeviceAsync("A", Room3FA);
        await AddDeviceAsync("M", Study, "sensor.study_temp");

        var result = await SearchAsync(new DeviceQuery());

        result.Select(d => $"{d.Room.Floor.Name}/{d.Room.Name}/{d.Name}")
            .ShouldBe(["1F/客廳/Z", "2F/書房/M", "3F/房間A/A", "3F/房間A/B"]);
        result.Single(d => d.Name == "M").HaEntities.ShouldHaveSingleItem().EntityId.ShouldBe("sensor.study_temp");
    }

    // ---------- 稽核時間 ----------

    [Fact]
    public async Task SaveChanges_SetsCreatedAndUpdatedAtFromTimeProvider()
    {
        var id = await AddDeviceAsync("路由器", LivingRoom);
        _time.Now = _time.Now.AddHours(1);

        await using (var db = NewContext())
        {
            (await db.Devices.SingleAsync(d => d.Id == id, Ct)).Name = "主路由器";
            await db.SaveChangesAsync(Ct);
        }

        await using var context = NewContext();
        var device = await context.Devices.SingleAsync(d => d.Id == id, Ct);
        device.CreatedAt.ShouldBe(new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
        device.UpdatedAt.ShouldBe(new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc));
        device.CreatedAt.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public async Task AddLog_IsSavedWithDeviceInSameSaveChanges()
    {
        await using (var db = NewContext())
        {
            var repository = new DeviceRepository(db);
            var device = NewDevice("路由器", LivingRoom);
            repository.Add(device);
            repository.AddLog(new DeviceLog { Device = device, Action = LogAction.Create, NewValue = "{}" });
            await repository.SaveChangesAsync(Ct);
        }

        await using var context = NewContext();
        var log = await context.DeviceLogs.Include(l => l.Device).SingleAsync(Ct);
        log.Device.Name.ShouldBe("路由器");
        log.Action.ShouldBe(LogAction.Create);
        log.CreatedAt.ShouldBe(_time.Now.UtcDateTime);
    }

    [Fact]
    public async Task GetRecentLogsAsync_ReturnsNewestFirstForThatDeviceOnly()
    {
        int id;
        await using (var db = NewContext())
        {
            var device = NewDevice("路由器", LivingRoom);
            var other = NewDevice("交換器", LivingRoom);
            db.AddRange(device, other);
            db.DeviceLogs.Add(new DeviceLog { Device = other, Action = LogAction.Create });
            foreach (var email in new[] { null, "a@example.com", "b@example.com" })
            {
                // 同一次儲存的 CreatedAt 相同，由 Id 決定先後
                db.DeviceLogs.Add(new DeviceLog { Device = device, Action = LogAction.Update, UserEmail = email });
            }

            await db.SaveChangesAsync(Ct);
            id = device.Id;
        }

        await using var context = NewContext();
        var logs = await new DeviceRepository(context).GetRecentLogsAsync(id, 2, Ct);

        logs.Select(l => l.UserEmail).ShouldBe(["b@example.com", "a@example.com"]);
    }

    // ---------- helpers ----------

    private AppDbContext NewContext() => PostgresFixture.CreateDbContext(_connectionString, _time);

    private async Task<IReadOnlyList<Device>> SearchAsync(DeviceQuery query)
    {
        await using var db = NewContext();
        return await new DeviceRepository(db).SearchAsync(query, Ct);
    }

    private static Device NewDevice(string name, int roomId) => new()
    {
        Name = name,
        Type = DeviceType.OtherIoT,
        RoomId = roomId,
        Source = DeviceSource.Manual
    };

    private async Task<int> AddDeviceAsync(
        string name,
        int roomId,
        string? entityId = null,
        DeviceType type = DeviceType.OtherIoT,
        ConnectionStatus status = ConnectionStatus.Unknown)
    {
        await using var db = NewContext();
        var repository = new DeviceRepository(db);
        var device = NewDevice(name, roomId);
        device.Type = type;
        device.ConnectionStatus = status;
        if (entityId is not null)
        {
            device.Source = DeviceSource.HomeAssistant;
            device.HaEntities.Add(new HaEntity { EntityId = entityId, Role = HaEntityRole.Temperature });
        }

        repository.Add(device);
        await repository.SaveChangesAsync(Ct);
        return device.Id;
    }
}
