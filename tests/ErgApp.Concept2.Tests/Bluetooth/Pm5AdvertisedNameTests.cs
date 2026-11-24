using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5AdvertisedNameTests
{
    [Theory]
    [InlineData("PM5 430123456", "430123456")]
    [InlineData("PM5 430123456 Row", "430123456")]
    public void TryReadSerialNumber_FromAPm5Name_ReadsTheSerial(string advertisedName, string expectedSerial)
    {
        Assert.True(Pm5AdvertisedName.TryReadSerialNumber(advertisedName, out string? serialNumber));
        Assert.Equal(expectedSerial, serialNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("PM5")]
    [InlineData("PM5 ")]
    [InlineData("PM4 430123456")]
    [InlineData("pm5 430123456")]
    [InlineData("PM5 ABC")]
    [InlineData("Heart Rate 123")]
    public void TryReadSerialNumber_FromAnythingElse_Fails(string? advertisedName)
    {
        Assert.False(Pm5AdvertisedName.TryReadSerialNumber(advertisedName, out string? serialNumber));
        Assert.Null(serialNumber);
    }
}
