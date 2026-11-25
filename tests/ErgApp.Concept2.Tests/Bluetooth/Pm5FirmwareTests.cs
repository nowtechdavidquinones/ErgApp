using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5FirmwareTests
{
    [Theory]
    [InlineData("39.037", Pm5MachineFamily.Rower)]
    [InlineData("172.067", Pm5MachineFamily.Rower)]
    [InlineData("217.067", Pm5MachineFamily.Rower)]
    [InlineData("262.067", Pm5MachineFamily.Rower)]
    [InlineData("459.067", Pm5MachineFamily.Rower)]
    [InlineData("336.067", Pm5MachineFamily.BikeErg)]
    [InlineData("369.067", Pm5MachineFamily.BikeErg)]
    [InlineData("412.067", Pm5MachineFamily.BikeErg)]
    [InlineData("559.067", Pm5MachineFamily.BikeErg)]
    [InlineData("739.037", Pm5MachineFamily.SkiErg)]
    [InlineData("878.067", Pm5MachineFamily.SkiErg)]
    [InlineData("917.067", Pm5MachineFamily.SkiErg)]
    [InlineData("962.067", Pm5MachineFamily.SkiErg)]
    [InlineData("506.067", Pm5MachineFamily.SkiErg)]
    public void Family_FromEachPublishedFirmwareSeries_GivesItsMachine(string revision, Pm5MachineFamily family)
    {
        Assert.Equal(family, Pm5Firmware.Family(revision));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("beta")]
    [InlineData("650.001")]
    [InlineData("1200.000")]
    public void Family_FromAnUnreadableOrUnpublishedRevision_IsUnknown(string? revision)
    {
        Assert.Equal(Pm5MachineFamily.Unknown, Pm5Firmware.Family(revision));
    }

    [Fact]
    public void Family_WithSpacesAndASuffix_StillReadsTheVersion()
    {
        Assert.Equal(Pm5MachineFamily.BikeErg, Pm5Firmware.Family(" 336.067-b "));
    }
}
