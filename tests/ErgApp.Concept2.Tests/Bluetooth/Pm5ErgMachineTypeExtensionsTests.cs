using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Concept2.Tests.Bluetooth;

public sealed class Pm5ErgMachineTypeExtensionsTests
{
    [Theory]
    [InlineData(Pm5ErgMachineType.StaticD)]
    [InlineData(Pm5ErgMachineType.StaticE)]
    [InlineData(Pm5ErgMachineType.SlidesE)]
    [InlineData(Pm5ErgMachineType.LinkedDynamic)]
    [InlineData(Pm5ErgMachineType.StaticDyno)]
    [InlineData(Pm5ErgMachineType.MultiErgRow)]
    public void Family_OfRowers_IsRower(Pm5ErgMachineType machineType)
    {
        Assert.Equal(Pm5MachineFamily.Rower, machineType.Family());
    }

    [Theory]
    [InlineData(Pm5ErgMachineType.StaticSki)]
    [InlineData(Pm5ErgMachineType.StaticSkiSimulator)]
    [InlineData(Pm5ErgMachineType.MultiErgSki)]
    public void Family_OfSkiErgs_IsSkiErg(Pm5ErgMachineType machineType)
    {
        Assert.Equal(Pm5MachineFamily.SkiErg, machineType.Family());
    }

    [Theory]
    [InlineData(Pm5ErgMachineType.Bike)]
    [InlineData(Pm5ErgMachineType.BikeArms)]
    [InlineData(Pm5ErgMachineType.BikeNoArms)]
    [InlineData(Pm5ErgMachineType.BikeSimulator)]
    [InlineData(Pm5ErgMachineType.MultiErgBike)]
    public void Family_OfBikeErgs_IsBikeErg(Pm5ErgMachineType machineType)
    {
        Assert.Equal(Pm5MachineFamily.BikeErg, machineType.Family());
    }

    [Theory]
    [InlineData((byte)4)]
    [InlineData((byte)250)]
    public void Family_OfAnUnlistedValue_IsUnknown(byte rawValue)
    {
        Assert.Equal(Pm5MachineFamily.Unknown, ((Pm5ErgMachineType)rawValue).Family());
    }
}
