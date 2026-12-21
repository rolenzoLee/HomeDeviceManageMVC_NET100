using System.Globalization;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;

namespace HomeDevice.Core.Services;

/// <summary>
/// 把平面的設備清單（每台指向自己的上游）組成樹。純函式，不碰資料庫或 HA。
/// </summary>
internal static class NetworkTopologyBuilder
{
    public static NetworkTopologyDto Build(IReadOnlyList<(Device Device, ConnectionStatus Status)> items)
    {
        var byId = items.ToDictionary(i => i.Device.Id);

        // 上游不在清單中（例如已軟刪除）時，視為沒有上游
        int? ParentOf(Device d) => d.ParentDeviceId is { } p && byId.ContainsKey(p) ? p : null;

        var childrenOf = items
            .Where(i => ParentOf(i.Device) is not null)
            .ToLookup(i => ParentOf(i.Device)!.Value);

        var visited = new HashSet<int>();

        TopologyNodeDto BuildNode((Device Device, ConnectionStatus Status) item)
        {
            visited.Add(item.Device.Id);
            var children = Order(childrenOf[item.Device.Id])
                .Where(c => !visited.Contains(c.Device.Id)) // 資料異常形成循環時不會無限遞迴
                .Select(BuildNode)
                .ToList();
            return ToNode(item, children);
        }

        var roots = new List<TopologyNodeDto>();
        var unlinked = new List<TopologyNodeDto>();

        foreach (var item in Order(items.Where(i => ParentOf(i.Device) is null)))
        {
            var isNetworkDevice = DeviceService.UplinkTypes.Contains(item.Device.Type);
            if (isNetworkDevice || childrenOf[item.Device.Id].Any())
            {
                roots.Add(BuildNode(item));
            }
            else
            {
                visited.Add(item.Device.Id);
                unlinked.Add(ToNode(item, []));
            }
        }

        // 只剩循環裡的設備沒走到：照樣列出來，讓使用者能找到並修正
        unlinked.AddRange(Order(items.Where(i => !visited.Contains(i.Device.Id))).Select(i => ToNode(i, [])));

        return new NetworkTopologyDto
        {
            Roots = roots,
            Unlinked = unlinked,
            DeviceCount = items.Count,
            OnlineCount = items.Count(i => i.Status == ConnectionStatus.Online)
        };
    }

    /// <summary>有埠號的依數字排（2 在 10 前面），沒填埠號的排後面，再依名稱</summary>
    private static IEnumerable<(Device Device, ConnectionStatus Status)> Order(
        IEnumerable<(Device Device, ConnectionStatus Status)> items) =>
        items
            .OrderBy(i => PortNumber(i.Device.UplinkPort) ?? int.MaxValue)
            .ThenBy(i => i.Device.UplinkPort ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Device.Name, StringComparer.Create(CultureInfo.InvariantCulture, ignoreCase: true))
            .ThenBy(i => i.Device.Id);

    /// <summary>取出埠名稱中的第一串數字，例如 "LAN 3" → 3；沒有數字回傳 null</summary>
    internal static int? PortNumber(string? port)
    {
        if (string.IsNullOrEmpty(port))
        {
            return null;
        }

        var digits = new string(port.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private static TopologyNodeDto ToNode((Device Device, ConnectionStatus Status) item, IReadOnlyList<TopologyNodeDto> children) => new()
    {
        Id = item.Device.Id,
        Name = item.Device.Name,
        Type = item.Device.Type,
        FloorName = item.Device.Room?.Floor?.Name ?? string.Empty,
        RoomName = item.Device.Room?.Name ?? string.Empty,
        Status = item.Status,
        IpAddress = item.Device.IpAddress,
        LanIpAddress = item.Device.LanIpAddress,
        LanPrefixLength = item.Device.LanPrefixLength,
        UplinkPort = item.Device.UplinkPort,
        Children = children
    };
}
