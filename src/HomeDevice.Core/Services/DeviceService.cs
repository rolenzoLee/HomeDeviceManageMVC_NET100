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
    internal const string BrandField = nameof(DeviceInput.Brand);
    internal const string ModelField = nameof(DeviceInput.Model);
    internal const string NotesField = nameof(DeviceInput.Notes);
    internal const string ParentField = nameof(DeviceInput.ParentDeviceId);
    internal const string UplinkPortField = nameof(DeviceInput.UplinkPort);
    internal const string LanIpField = nameof(DeviceInput.LanIpAddress);
    internal const string LanPrefixField = nameof(DeviceInput.LanPrefixLength);
    internal const string DhcpStartField = nameof(DeviceInput.DhcpRangeStart);
    internal const string DhcpEndField = nameof(DeviceInput.DhcpRangeEnd);

    /// <summary>可以當作上游、讓其他設備接上去的類型</summary>
    public static readonly IReadOnlySet<DeviceType> UplinkTypes =
        new HashSet<DeviceType> { DeviceType.Modem, DeviceType.Router, DeviceType.NetworkSwitch };

    /// <summary>有 LAN 網段（會發 IP 給下游）的類型</summary>
    public static readonly IReadOnlySet<DeviceType> LanTypes =
        new HashSet<DeviceType> { DeviceType.Modem, DeviceType.Router };

    /// <summary>往上找上游時的最大層數，防止資料異常時無限迴圈</summary>
    private const int MaxTopologyDepth = 32;

    /// <summary>詳細頁顯示的異動紀錄筆數</summary>
    internal const int RecentLogCount = 10;

    internal const string DuplicateNameMessage = "此房間已有同名的設備";

    private static readonly JsonSerializerOptions LogJsonOptions = new()
    {
        // 中文直接存成可讀文字，方便查稽核紀錄
        Encoder = JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };

    private readonly IDeviceRepository _devices;
    private readonly IRoomRepository _rooms;
    private readonly IHomeAssistantClient _homeAssistant;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<DeviceService> _logger;

    public DeviceService(
        IDeviceRepository devices,
        IRoomRepository rooms,
        IHomeAssistantClient homeAssistant,
        ICurrentUser currentUser,
        ILogger<DeviceService> logger)
    {
        _devices = devices;
        _rooms = rooms;
        _homeAssistant = homeAssistant;
        _currentUser = currentUser;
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

    public async Task<NetworkTopologyDto> GetTopologyAsync(CancellationToken cancellationToken = default)
    {
        var devices = await _devices.SearchAsync(new DeviceQuery(), cancellationToken);
        var states = await LoadHaStatesIfNeededAsync(devices, cancellationToken);
        return NetworkTopologyBuilder.Build(devices.Select(d => (d, ResolveStatus(d, states))).ToList());
    }

    public async Task<ServiceResult<DeviceDetailsDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var device = await _devices.GetByIdAsync(id, cancellationToken);
        if (device is null)
        {
            return ServiceResult<DeviceDetailsDto>.NotFoundResult();
        }

        var states = await LoadHaStatesIfNeededAsync([device], cancellationToken);
        var gateway = await FindGatewayDeviceAsync(device, cancellationToken);
        var logs = await _devices.GetRecentLogsAsync(id, RecentLogCount, cancellationToken);
        return ServiceResult<DeviceDetailsDto>.Success(ToDetails(device, ResolveStatus(device, states), gateway, logs));
    }

    /// <summary>
    /// 找出提供預設閘道的設備：往上游走，穿過交換器（第 2 層設備，沒有自己的網段），
    /// 停在第一台有 LAN IP 的路由器 / 數據機。
    /// </summary>
    private async Task<Device?> FindGatewayDeviceAsync(Device device, CancellationToken cancellationToken)
    {
        var current = device.ParentDevice;
        for (var depth = 0; current is not null && depth < MaxTopologyDepth; depth++)
        {
            if (current.LanIpAddress is not null)
            {
                return current;
            }

            if (current.Type != DeviceType.NetworkSwitch || current.ParentDeviceId is not { } nextId)
            {
                return null; // 路由器沒填 LAN、或已經到樹根：不知道閘道
            }

            current = await _devices.GetByIdAsync(nextId, cancellationToken);
        }

        return null;
    }

    public async Task<IReadOnlyList<RoomOptionDto>> GetRoomOptionsAsync(CancellationToken cancellationToken = default)
    {
        var rooms = await _rooms.GetAllAsync(cancellationToken);
        return rooms.Select(r => new RoomOptionDto(r.Id, r.Name, r.FloorId, r.Floor?.Name ?? string.Empty)).ToList();
    }

    public async Task<IReadOnlyList<DeviceOptionDto>> GetUplinkOptionsAsync(int? excludeId = null, CancellationToken cancellationToken = default)
    {
        var devices = await _devices.SearchAsync(new DeviceQuery(), cancellationToken);
        return devices
            .Where(d => UplinkTypes.Contains(d.Type) && d.Id != excludeId)
            .Select(d => new DeviceOptionDto(d.Id, d.Name, d.Type, d.Room?.Floor?.Name ?? string.Empty))
            .ToList();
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
            UserEmail = _currentUser.Email,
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
            UserEmail = _currentUser.Email,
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

        // 下游還有設備時不能刪，否則樹狀圖會斷掉一截（下游指向一台看不到的設備）
        var children = await _devices.CountChildrenAsync(id, cancellationToken);
        if (children > 0)
        {
            return ServiceResult.Failure(new Dictionary<string, string>
            {
                [string.Empty] = $"還有 {children} 台設備接在這台設備下游，請先把它們改接到其他設備"
            });
        }

        var snapshot = Snapshot(device);

        // 軟刪除：資料列保留；HA 實體對應移除，讓同一個 entity_id 之後可以指派給新設備（原對應記在 Log 裡）
        device.IsDeleted = true;
        device.HaEntities.Clear();

        _devices.AddLog(new DeviceLog
        {
            Device = device,
            UserEmail = _currentUser.Email,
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
        IReadOnlyList<HaEntityInput> HaEntities,
        string? Brand,
        string? Model,
        string? Notes,
        int? ParentDeviceId,
        string? UplinkPort,
        string? LanIpAddress,
        int? LanPrefixLength,
        string? DhcpRangeStart,
        string? DhcpRangeEnd);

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

        var ip = NormalizeIp(input.IpAddress, IpField, errors);
        var mac = NormalizeMac(input.MacAddress, errors);
        var entities = NormalizeEntities(input, errors);

        var brand = NormalizeText(input.Brand, Device.BrandMaxLength, BrandField, "品牌", errors);
        var model = NormalizeText(input.Model, Device.ModelMaxLength, ModelField, "型號", errors);
        var notes = NormalizeText(input.Notes, Device.NotesMaxLength, NotesField, "說明", errors);

        var parentId = input.ParentDeviceId;
        var uplinkPort = NormalizeText(input.UplinkPort, Device.UplinkPortMaxLength, UplinkPortField, "上游連接埠", errors);
        if (parentId is null)
        {
            uplinkPort = null; // 沒有上游就沒有連接埠
        }
        else
        {
            var parentError = await ValidateParentAsync(parentId.Value, excludeId, cancellationToken);
            if (parentError is not null)
            {
                errors[ParentField] = parentError;
            }
        }

        var lan = NormalizeLan(input, type, errors);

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

        return (new NormalizedInput(
            name, type, roomId, input.Source, ip, mac, entities,
            brand, model, notes, parentId, uplinkPort,
            lan.LanIp, lan.Prefix, lan.DhcpStart, lan.DhcpEnd), errors);
    }

    /// <summary>上游設備要存在、類型可當上游，而且不能形成環（自己接自己、或接到自己的下游）</summary>
    private async Task<string?> ValidateParentAsync(int parentId, int? selfId, CancellationToken cancellationToken)
    {
        if (parentId == selfId)
        {
            return "設備不能接在自己下面";
        }

        var parent = await _devices.GetByIdAsync(parentId, cancellationToken);
        if (parent is null)
        {
            return "上游設備不存在";
        }

        if (!UplinkTypes.Contains(parent.Type))
        {
            return "上游設備必須是數據機、路由器或網路交換器";
        }

        // 從上游一路往上走，如果走到自己，代表會形成環
        var current = parent;
        for (var depth = 0; selfId is not null && current.ParentDeviceId is { } nextId; depth++)
        {
            if (nextId == selfId)
            {
                return "不能接到自己的下游設備，這樣會形成迴圈";
            }

            if (depth >= MaxTopologyDepth)
            {
                return "網路層數過深，請檢查上游設定";
            }

            current = await _devices.GetByIdAsync(nextId, cancellationToken);
            if (current is null)
            {
                break;
            }
        }

        return null;
    }

    private sealed record LanSettings(string? LanIp, int? Prefix, string? DhcpStart, string? DhcpEnd);

    /// <summary>LAN 設定只對路由器 / 數據機有效；其他類型一律清空（就像手動設備會忽略 HA 實體）</summary>
    private static LanSettings NormalizeLan(DeviceInput input, DeviceType type, Dictionary<string, string> errors)
    {
        if (!LanTypes.Contains(type))
        {
            return new LanSettings(null, null, null, null);
        }

        var lanIp = NormalizeIpv4(input.LanIpAddress, LanIpField, "LAN IP", errors);
        var prefix = input.LanPrefixLength;
        var dhcpStart = NormalizeIpv4(input.DhcpRangeStart, DhcpStartField, "DHCP 起始位址", errors);
        var dhcpEnd = NormalizeIpv4(input.DhcpRangeEnd, DhcpEndField, "DHCP 結束位址", errors);

        if (prefix is not null and not (>= 1 and <= 32))
        {
            errors[LanPrefixField] = "前綴長度要在 1 到 32 之間，家用網路通常是 24";
        }

        if (lanIp is null)
        {
            if (prefix is not null || dhcpStart is not null || dhcpEnd is not null)
            {
                errors[LanIpField] = "要填 LAN IP，前綴長度與 DHCP 範圍才有意義";
            }

            return new LanSettings(null, prefix, dhcpStart, dhcpEnd);
        }

        if (prefix is null)
        {
            errors[LanPrefixField] = "請填 LAN 網段的前綴長度，例如 24（= 255.255.255.0）";
        }
        else if (!errors.ContainsKey(LanPrefixField))
        {
            if (dhcpStart is not null && !errors.ContainsKey(DhcpStartField) && !Ipv4Subnet.Contains(lanIp, prefix, dhcpStart))
            {
                errors[DhcpStartField] = "DHCP 起始位址不在 LAN 網段內";
            }

            if (dhcpEnd is not null && !errors.ContainsKey(DhcpEndField) && !Ipv4Subnet.Contains(lanIp, prefix, dhcpEnd))
            {
                errors[DhcpEndField] = "DHCP 結束位址不在 LAN 網段內";
            }
        }

        if (dhcpStart is not null && dhcpEnd is not null &&
            !errors.ContainsKey(DhcpStartField) && !errors.ContainsKey(DhcpEndField) &&
            !Ipv4Subnet.IsInOrder(dhcpStart, dhcpEnd))
        {
            errors[DhcpEndField] = "DHCP 結束位址不能小於起始位址";
        }

        return new LanSettings(lanIp, prefix, dhcpStart, dhcpEnd);
    }

    private static string? NormalizeIpv4(string? value, string field, string label, Dictionary<string, string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Count(c => c == '.') == 3 && Ipv4Subnet.TryParse(trimmed, out _))
        {
            return IPAddress.Parse(trimmed).ToString();
        }

        errors[field] = $"{label}格式不正確，例如 192.168.1.1";
        return trimmed;
    }

    private static string? NormalizeText(string? value, int maxLength, string field, string label, Dictionary<string, string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            errors[field] = $"{label}不可超過 {maxLength} 個字";
        }

        return trimmed;
    }

    private static string? NormalizeIp(string? value, string field, Dictionary<string, string> errors)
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

        errors[field] = "IP 位址格式不正確";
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
        device.Brand = input.Brand;
        device.Model = input.Model;
        device.Notes = input.Notes;
        device.ParentDeviceId = input.ParentDeviceId;
        device.UplinkPort = input.UplinkPort;
        device.LanIpAddress = input.LanIpAddress;
        device.LanPrefixLength = input.LanPrefixLength;
        device.DhcpRangeStart = input.DhcpRangeStart;
        device.DhcpRangeEnd = input.DhcpRangeEnd;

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
        [nameof(Device.Brand)] = device.Brand,
        [nameof(Device.Model)] = device.Model,
        [nameof(Device.Notes)] = device.Notes,
        [nameof(Device.ParentDeviceId)] = device.ParentDeviceId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [nameof(Device.UplinkPort)] = device.UplinkPort,
        [nameof(Device.LanIpAddress)] = device.LanIpAddress,
        [nameof(Device.LanPrefixLength)] = device.LanPrefixLength?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [nameof(Device.DhcpRangeStart)] = device.DhcpRangeStart,
        [nameof(Device.DhcpRangeEnd)] = device.DhcpRangeEnd,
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

    private static DeviceDetailsDto ToDetails(
        Device device, ConnectionStatus status, Device? gateway, IReadOnlyList<DeviceLog> logs) => new()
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
        Brand = device.Brand,
        Model = device.Model,
        Notes = device.Notes,
        ParentDeviceId = device.ParentDeviceId,
        ParentDeviceName = device.ParentDevice?.Name,
        UplinkPort = device.UplinkPort,
        DefaultGateway = gateway?.LanIpAddress,
        IpOutsideUplinkSubnet =
            gateway is { LanIpAddress: not null, LanPrefixLength: not null } &&
            Ipv4Subnet.TryParse(device.IpAddress, out _) &&
            !Ipv4Subnet.Contains(gateway.LanIpAddress, gateway.LanPrefixLength, device.IpAddress),
        LanIpAddress = device.LanIpAddress,
        LanPrefixLength = device.LanPrefixLength,
        DhcpRangeStart = device.DhcpRangeStart,
        DhcpRangeEnd = device.DhcpRangeEnd,
        Status = status,
        LastSeenAt = device.LastSeenAt,
        CreatedAt = device.CreatedAt,
        UpdatedAt = device.UpdatedAt,
        HaEntities = device.HaEntities
            .OrderBy(e => e.Role).ThenBy(e => e.EntityId, StringComparer.Ordinal)
            .Select(e => new HaEntityDto(e.EntityId, e.Role))
            .ToList(),
        RecentLogs = logs.Select(l => new DeviceLogDto(l.Action, l.UserEmail, l.CreatedAt)).ToList()
    };
}
