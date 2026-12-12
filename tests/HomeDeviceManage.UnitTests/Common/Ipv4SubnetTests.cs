using HomeDevice.Core.Common;

namespace HomeDeviceManage.UnitTests.Common;

public class Ipv4SubnetTests
{
    [Theory]
    [InlineData(24, "255.255.255.0")]
    [InlineData(16, "255.255.0.0")]
    [InlineData(30, "255.255.255.252")]
    [InlineData(32, "255.255.255.255")]
    [InlineData(0, "0.0.0.0")]
    public void ToMask_PrefixLength_ReturnsDottedMask(int prefix, string expected)
    {
        Ipv4Subnet.ToMask(prefix).ShouldBe(expected);
    }

    [Theory]
    [InlineData("192.168.213.1", 24, "192.168.213.34", true)]
    [InlineData("192.168.213.1", 24, "192.168.213.255", true)]
    [InlineData("192.168.213.1", 24, "192.168.100.2", false)]
    [InlineData("192.168.50.1", 16, "192.168.213.5", true)]
    [InlineData("192.168.1.1", 24, "not-an-ip", false)]
    [InlineData("192.168.1.1", 24, "fe80::1", false)]
    [InlineData("192.168.1.1", null, "192.168.1.5", false)]
    public void Contains_ReturnsWhetherAddressIsInSubnet(string network, int? prefix, string address, bool expected)
    {
        Ipv4Subnet.Contains(network, prefix, address).ShouldBe(expected);
    }

    [Theory]
    [InlineData("192.168.1.10", "192.168.1.100", true)]
    [InlineData("192.168.1.10", "192.168.1.10", true)]
    [InlineData("192.168.1.100", "192.168.1.10", false)]
    public void IsInOrder_ComparesNumerically(string a, string b, bool expected)
    {
        // 數值比較：字串比較會把 .100 排在 .20 前面
        Ipv4Subnet.IsInOrder(a, b).ShouldBe(expected);
    }
}
