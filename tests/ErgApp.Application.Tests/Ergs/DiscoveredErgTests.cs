using ErgApp.Application.Ergs;

namespace ErgApp.Application.Tests.Ergs;

public sealed class DiscoveredErgTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Constructor_WithBlankDeviceId_Throws(string deviceId)
    {
        Assert.Throws<ArgumentException>(() => new DiscoveredErg(deviceId, "430000001"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Constructor_WithBlankSerialNumber_Throws(string serialNumber)
    {
        Assert.Throws<ArgumentException>(() => new DiscoveredErg("device-1", serialNumber));
    }

    [Fact]
    public void Constructor_KeepsIdentifiers()
    {
        DiscoveredErg erg = new("device-1", "430000001");

        Assert.Equal("device-1", erg.DeviceId);
        Assert.Equal("430000001", erg.SerialNumber);
    }
}
