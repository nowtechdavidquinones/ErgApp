using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Machines;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5MachineFamilyExtensionsTests
{
    [Theory]
    [InlineData(Pm5MachineFamily.Rower, MachineType.RowErg)]
    [InlineData(Pm5MachineFamily.SkiErg, MachineType.SkiErg)]
    [InlineData(Pm5MachineFamily.BikeErg, MachineType.BikeErg)]
    public void TryToMachineType_WithAKnownFamily_ReturnsItsMachine(Pm5MachineFamily family, MachineType expected)
    {
        Assert.True(family.TryToMachineType(out MachineType? machine));
        Assert.Equal(expected, machine);
    }

    [Fact]
    public void TryToMachineType_WithAnUnknownFamily_Fails()
    {
        Assert.False(Pm5MachineFamily.Unknown.TryToMachineType(out MachineType? machine));
        Assert.Null(machine);
    }
}
