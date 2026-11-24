using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Tests.Machines;

public sealed class MachineTypeExtensionsTests
{
    [Theory]
    [InlineData(MachineType.RowErg, 500)]
    [InlineData(MachineType.SkiErg, 500)]
    [InlineData(MachineType.BikeErg, 1000)]
    public void PaceReferenceDistance_MatchesThePerformanceMonitor(MachineType machine, int expectedMeters)
    {
        Assert.Equal(Distance.FromMeters(expectedMeters), machine.PaceReferenceDistance());
    }

    [Fact]
    public void PaceReferenceDistance_WithUnknownMachine_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((MachineType)99).PaceReferenceDistance());
    }
}
