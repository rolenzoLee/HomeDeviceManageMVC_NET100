using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace HomeDevice.Core.Common;

/// <summary>IPv4 網段計算：把位址轉成 32 位元整數，用前綴長度做遮罩比對</summary>
public static class Ipv4Subnet
{
    /// <summary>前綴長度轉成點分十進位遮罩，例如 24 → 255.255.255.0</summary>
    public static string ToMask(int prefixLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(prefixLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(prefixLength, 32);
        return ToAddress(MaskBits(prefixLength)).ToString();
    }

    /// <summary>address 是否和 networkAddress 位於同一個 /prefixLength 網段；任一參數不是 IPv4 時回傳 false</summary>
    public static bool Contains(string? networkAddress, int? prefixLength, string? address)
    {
        if (prefixLength is not (>= 0 and <= 32) ||
            !TryParse(networkAddress, out var network) ||
            !TryParse(address, out var candidate))
        {
            return false;
        }

        var mask = MaskBits(prefixLength.Value);
        return (network & mask) == (candidate & mask);
    }

    /// <summary>a 是否小於等於 b（兩者都要是 IPv4）</summary>
    public static bool IsInOrder(string a, string b) =>
        TryParse(a, out var first) && TryParse(b, out var second) && first <= second;

    public static bool TryParse(string? value, out uint address)
    {
        address = 0;
        if (value is null ||
            !IPAddress.TryParse(value, out var ip) ||
            ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        address = BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
        return true;
    }

    private static uint MaskBits(int prefixLength) =>
        prefixLength == 0 ? 0 : uint.MaxValue << (32 - prefixLength);

    private static IPAddress ToAddress(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return new IPAddress(bytes);
    }
}
