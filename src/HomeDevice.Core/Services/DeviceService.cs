using System.Net;
using System.Net.Sockets;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using HomeDevice.Core.Common;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace HomeDevice.Core.Services;

/// <summary>
/// 設備的商業邏輯。驗證失敗回傳 <see cref="ServiceResult"/>，不以例外表示。
/// </summary>
public sealed partial class DeviceService : IDeviceService
{
    // Errors 的 key 與表單欄位名稱一致，Controller 可直接放進 ModelState
    internal const string NameField = nameof(DeviceInput.Name);
    internal const string TypeField = nameof(DeviceInput.Type);
    internal const string RoomField = nameof(DeviceInput.RoomId);
    internal const string SourceField = nameof(DeviceInput.Source);
    internal const string IpField = nameof(DeviceInput.IpAddress);
    internal const string MacField = nameof(DeviceInput.MacAddress);
    internal const string HaEntitiesField = nameof(DeviceInput.HaEntities);

    internal const string DuplicateNameMessage = "此房間已有同名的設備";

    private static readonly JsonSerializerOptions LogJsonOptions = new()
    {
        // 中文直接存成可讀文字，方便查稽核紀錄
        Encoder = JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };

    private readonly IDeviceRepository _devices;
    private readonly IRoomRepository _rooms;
    private readonly IHomeAssistantClient _homeAssistant;
    private readonly ILogger<DeviceService> _logger;

    public DeviceService(
        IDeviceRepository devices,
        IRoomRepository rooms,
        IHomeAssistantClient homeAssistant,
        ILogger<DeviceService> logger)
    {
        _devices = devices;
        _rooms = rooms;
        _homeAssistant = homeAssistant;
        _logger = logger;
    }

    // ---------- 查詢 ----------

    public async Task<IReadOnlyList<DeviceSummaryDto>> SearchAsync(DeviceQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // 無法辨識的狀態值不會符合任何設備
        if (query.Status is { } requested && !Enum.IsDefined(requested))
        {
            return [];
        }

        // 狀態要在套用 HA 即時狀態「之後」才能篩選，所以不交給資料庫處理
        var dbQuery = new DeviceQuery
        {
            Name = string.IsNullOrWhiteSpace(query.Name) ? null : query.Name.Trim(),
            Type = query.Type,
            FloorId = query.FloorId,
            RoomId = query.RoomId
        };

        var devices = await _devices.SearchAsync(dbQuery, cancellationToken);
        var states = await LoadHaStatesIfNeededAsync(devices, cancellationToken);

        var items = devices.Select(d => ToSummary(d, ResolveStatus(d, states)));
        if (query.Status is { } status)
        {
            items = items.Where(i => i.Status == status);
        }

        return items.ToList();
    }

    public async Task<ServiceResult<DeviceDetailsDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var device = await _devices.GetByIdAsync(id, cancellationToken);
        if (device is null)
        {
            return ServiceResult<DeviceDetailsDto>.NotFoundResult();
        }

        var states = await LoadHaStatesIfNeededAsync([device], cancellationToken);
        return ServiceResult<DeviceDetailsDto>.Success(ToDetails(device, ResolveStatus(device, states)));
    }

    public async Task<IReadOnlyList<RoomOptionDto>> GetRoomOptionsAsync(CancellationToken cancellationToken = default)
    {
        var rooms = await _rooms.GetAllAsync(cancellationToken);
        return rooms.Select(r => new RoomOptionDto(r.Id, r.Name, r.FloorId, r.Floor?.Name ?? string.Empty)).ToList();
    }

    // ---------- 新增 / 編輯 / 刪除 ----------

    public async Task<ServiceResult<int>> CreateAsync(DeviceInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var (normalized, errors) = await ValidateAsync(input, excludeId: null, cancellationToken);
        if (errors.Count > 0)
        {
            return ServiceResult<int>.Failure(errors);
        }

        var device = new Device
        {
            ConnectionStatus = ConnectionStatus.Unknown // 新設備在第一次同步前狀態未知
        };
        Apply(device, normalized);

        _devices.Add(device);
        _devices.AddLog(new DeviceLog
        {
            Device = device,
            Action = LogAction.Create,
            NewValue = ToJson(Snapshot(device))
        });

        var conflict = await TrySaveAsync(cancellationToken);
        if (conflict is not null)
        {
            return ServiceResult<int>.Failure(conflict);
        }

        _logger.LogInformation("已新增設備 {DeviceId} {DeviceName}", device.Id, device.Name);
        return ServiceResult<int>.Success(device.Id);
    }

    public async Task<ServiceResult> UpdateAsync(int id, DeviceInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var device = await _devices.GetByIdAsync(id, cancellationToken);
        if (device is null)
        {
            return ServiceResult.NotFoundResult();
        }

        var (normalized, errors) = await ValidateAsync(input, excludeId: id, cancellationToken);
        if (errors.Count > 0)
        {
            return ServiceResult.Failure(errors);
        }

        var before = Snapshot(device);
        Apply(device, normalized);
        var after = Snapshot(device);

        // 稽核紀錄只存有變動的欄位
        var changed = before.Keys.Where(k => before[k] != after[k]).ToList();
        if (changed.Count == 0)
        {
            return ServiceResult.Success();
        }

        _devices.AddLog(new DeviceLog
        {
            Device = device,
            Action = LogAction.Update,
            OldValue = ToJson(changed.ToDictionary(k => k, k => before[k])),
            NewValue = ToJson(changed.ToDictionary(k => k, k => after[k]))
        });

        var conflict = await TrySaveAsync(cancellationToken);
        if (conflict is not null)
        {
            return ServiceResult.Failure(conflict);
        }

        _logger.LogInformation("已更新設備 {DeviceId}，變動欄位：{Fields}", device.Id, string.Join(", ", changed));
        return ServiceResult.Success();
    }

    public async Task<ServiceResult> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var device = await _devices.GetByIdAsync(id, cancellationToken);
        if (device is null || device.IsDeleted)
        {
            return ServiceResult.NotFoundResult();
        }

        var snapshot = Snapshot(device);

        // 軟刪除：資料列保留；HA 實體對應移除，讓同一個 entity_id 之後可以指派給新設備（原對應記在 Log 裡）
        device.IsDeleted = true;
        device.HaEntities.Clear();

        _devices.AddLog(new DeviceLog
        {
            Device = device,
            Action = LogAction.Delete,
            OldValue = ToJson(snapshot)
        });

        await _devices.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("已刪除（軟刪除）設備 {DeviceId}", device.Id);
        return ServiceResult.Success();
    }

    // ---------- 驗證 ----------

    private sealed record NormalizedInput(
        string Name,
        DeviceType Type,
        int RoomId,
        DeviceSource Source,
        string? IpAddress,
        string? MacAddress,
        IReadOnlyList<HaEntityInput> HaEntities);

    private async Task<(NormalizedInput Input, Dictionary<string, string> Errors)> ValidateAsync(
        DeviceInput input,
        int? excludeId,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string>();

        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            errors[NameField] = "請輸入設備名稱";
        }
        else if (name.Length > Device.NameMaxLength)
        {
            errors[NameField] = $"設備名稱不可超過 {Device.NameMaxLength} 個字";
        }

        if (input.Type is not { } type || !Enum.IsDefined(type))
        {
            errors[TypeField] = "請選擇設備類型";
            type = default;
        }

        if (!Enum.IsDefined(input.Source))
        {
            errors[SourceField] = "請選擇資料來源";
        }

        var roomId = input.RoomId ?? 0;
        if (input.RoomId is null)
        {
            errors[RoomField] = "請選擇房間";
        }
        else if (!await _rooms.ExistsAsync(roomId, cancellationToken))
        {
            errors[RoomField] = "房間不存在";
        }

        var ip = NormalizeIp(input.IpAddress, errors);
        var mac = NormalizeMac(input.MacAddress, errors);
        var entities = NormalizeEntities(input, errors);

        // 前面都通過才查資料庫的唯一性，避免多餘查詢
        if (errors.Count == 0)
        {
            if (await _devices.NameExistsInRoomAsync(roomId, name, excludeId, cancellationToken))
            {
                errors[NameField] = DuplicateNameMessage;
            }

            if (entities.Count > 0)
            {
                var inUse = await _devices.GetEntityIdsInUseAsync(
                    entities.Select(e => e.EntityId!).ToList(), excludeId, cancellationToken);
                if (inUse.Count > 0)
                {
                    errors[HaEntitiesField] = $"實體已被其他設備使用：{string.Join(", ", inUse)}";
                }
            }
        }

        return (new NormalizedInput(name, type, roomId, input.Source, ip, mac, entities), errors);
    }

    private static string? NormalizeIp(string? value, Dictionary<string, string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        // IPAddress.TryParse 會接受 "1" 這種簡寫，IPv4 這裡要求完整的四段
        if (IPAddress.TryParse(trimmed, out var address) &&
            (address.AddressFamily == AddressFamily.InterNetworkV6 || trimmed.Count(c => c == '.') == 3))
        {
            return address.ToString();
        }

        errors[IpField] = "IP 位址格式不正確";
        return trimmed;
    }

    private static string? NormalizeMac(string? value, Dictionary<string, string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (!MacRegex().IsMatch(trimmed))
        {
            errors[MacField] = "MAC 位址格式不正確，例如 AA:BB:CC:DD:EE:FF";
            return trimmed;
        }

        return trimmed.Replace('-', ':').ToUpperInvariant();
    }

    private static List<HaEntityInput> NormalizeEntities(DeviceInput input, Dictionary<string, string> errors)
    {
        // 手動設備不對應 HA 實體
        if (input.Source != DeviceSource.HomeAssistant)
        {
            return [];
        }

        var result = new List<HaEntityInput>();
        foreach (var entity in input.HaEntities ?? [])
        {
            var entityId = entity.EntityId?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(entityId) || result.Any(r => r.EntityId == entityId))
            {
                continue; // 空白列與重複的略過
            }

            if (entityId.Length > HaEntity.EntityIdMaxLength || !EntityIdRegex().IsMatch(entityId))
            {
                errors[HaEntitiesField] = $"實體 ID「{entityId}」格式不正確，例如 sensor.living_room_temperature";
            }
            else if (!Enum.IsDefined(entity.Role))
            {
                errors[HaEntitiesField] = $"實體「{entityId}」的角色不正確";
            }

            result.Add(new HaEntityInput { EntityId = entityId, Role = entity.Role });
        }

        if (result.Count == 0)
        {
            errors[HaEntitiesField] = "Home Assistant 來源的設備至少需要一個實體 ID";
        }

        return result;
    }

    [GeneratedRegex("^([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$")]
    private static partial Regex MacRegex();

    [GeneratedRegex("^[a-z0-9_]+\\.[a-z0-9_]+$")]
    private static partial Regex EntityIdRegex();

    // ---------- 寫入輔助 ----------

    private static void Apply(Device device, NormalizedInput input)
    {
        device.Name = input.Name;
        device.Type = input.Type;
        device.RoomId = input.RoomId;
        device.Source = input.Source;
        device.IpAddress = input.IpAddress;
        device.MacAddress = input.MacAddress;

        // 依 entity_id 比對：保留既有的（更新角色）、移除不再需要的、加入新的
        device.HaEntities.RemoveAll(e => input.HaEntities.All(i => i.EntityId != e.EntityId));
        foreach (var wanted in input.HaEntities)
        {
            var existing = device.HaEntities.FirstOrDefault(e => e.EntityId == wanted.EntityId);
            if (existing is null)
            {
                device.HaEntities.Add(new HaEntity { EntityId = wanted.EntityId!, Role = wanted.Role });
            }
            else
            {
                existing.Role = wanted.Role;
            }
        }
    }

    /// <summary>儲存；若撞到唯一索引（檢查後同時有人寫入），轉成欄位錯誤</summary>
    private async Task<Dictionary<string, string>?> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _devices.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (UniqueConstraintException ex)
        {
            _logger.LogWarning(ex, "儲存設備時違反唯一性約束 {Constraint}", ex.Constraint);
            return ex.Constraint switch
            {
                UniqueConstraint.DeviceNameInRoom => new() { [NameField] = DuplicateNameMessage },
                UniqueConstraint.HaEntityId => new() { [HaEntitiesField] = "實體已被其他設備使用" },
                _ => new() { [string.Empty] = "資料已被其他人修改，請重新整理後再試一次" }
            };
        }
    }

    private static Dictionary<string, string?> Snapshot(Device device) => new()
    {
        [nameof(Device.Name)] = device.Name,
        [nameof(Device.Type)] = device.Type.ToString(),
        [nameof(Device.RoomId)] = device.RoomId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [nameof(Device.Source)] = device.Source.ToString(),
        [nameof(Device.IpAddress)] = device.IpAddress,
        [nameof(Device.MacAddress)] = device.MacAddress,
        [nameof(Device.HaEntities)] = string.Join(", ", device.HaEntities
            .OrderBy(e => e.EntityId, StringComparer.Ordinal)
            .Select(e => $"{e.EntityId} ({e.Role})"))
    };

    private static string ToJson(Dictionary<string, string?> values) => JsonSerializer.Serialize(values, LogJsonOptions);

    // ---------- 狀態 ----------

    private async Task<IReadOnlyDictionary<string, HaEntityState>?> LoadHaStatesIfNeededAsync(
        IReadOnlyCollection<Device> devices,
        CancellationToken cancellationToken)
    {
        if (!devices.Any(IsHaLinked))
        {
            return null; // 沒有 HA 設備就不必呼叫 HA
        }

        try
        {
            var states = await _homeAssistant.GetStatesAsync(cancellationToken);
            return states
                .GroupBy(s => s.EntityId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }
        catch (HomeAssistantUnavailableException ex)
        {
            // HA 掛掉時頁面仍可使用，改顯示資料庫中最後已知的狀態
            _logger.LogWarning(ex, "無法取得 Home Assistant 狀態，改用資料庫中的最後狀態。");
            return null;
        }
    }

    private static bool IsHaLinked(Device device) =>
        device.Source == DeviceSource.HomeAssistant && device.HaEntities.Count > 0;

    private static ConnectionStatus ResolveStatus(Device device, IReadOnlyDictionary<string, HaEntityState>? states) =>
        states is not null && IsHaLinked(device)
            ? DeviceStatusResolver.Resolve(device.HaEntities.Select(e => e.EntityId), states)
            : device.ConnectionStatus;

    private static DeviceSummaryDto ToSummary(Device device, ConnectionStatus status) => new()
    {
        Id = device.Id,
        Name = device.Name,
        Type = device.Type,
        FloorName = device.Room?.Floor?.Name ?? string.Empty,
        RoomName = device.Room?.Name ?? string.Empty,
        Source = device.Source,
        Status = status,
        LastSeenAt = device.LastSeenAt
    };

    private static DeviceDetailsDto ToDetails(Device device, ConnectionStatus status) => new()
    {
        Id = device.Id,
        Name = device.Name,
        Type = device.Type,
        FloorId = device.Room?.FloorId ?? 0,
        FloorName = device.Room?.Floor?.Name ?? string.Empty,
        RoomId = device.RoomId,
        RoomName = device.Room?.Name ?? string.Empty,
        Source = device.Source,
        IpAddress = device.IpAddress,
        MacAddress = device.MacAddress,
        Status = status,
        LastSeenAt = device.LastSeenAt,
        CreatedAt = device.CreatedAt,
        UpdatedAt = device.UpdatedAt,
        HaEntities = device.HaEntities
            .OrderBy(e => e.Role).ThenBy(e => e.EntityId, StringComparer.Ordinal)
            .Select(e => new HaEntityDto(e.EntityId, e.Role))
            .ToList()
    };
}
