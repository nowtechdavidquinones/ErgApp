using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Machines;

public sealed class ErgTargetLimitsTests
{
    [Theory]
    [InlineData(MachineType.RowErg, 100, true)]
    [InlineData(MachineType.RowErg, 99, false)]
    [InlineData(MachineType.SkiErg, 50_000, true)]
    [InlineData(MachineType.SkiErg, 50_001, false)]
    [InlineData(MachineType.BikeErg, 100_000, true)]
    [InlineData(MachineType.BikeErg, 100_001, false)]
    public void Allows_Distances_FollowsWhatTheMonitorAccepts(MachineType machine, int meters, bool allowed)
    {
        Assert.Equal(allowed, ErgTargetLimits.Allows(machine, new DistanceTarget(Distance.FromMeters(meters))));
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(35_999, true)]
    [InlineData(36_000, false)]
    public void Allows_Times_FromTwentySecondsToJustUnderTenHours(int seconds, bool allowed)
    {
        Assert.Equal(allowed, ErgTargetLimits.Allows(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(seconds))));
    }
}
