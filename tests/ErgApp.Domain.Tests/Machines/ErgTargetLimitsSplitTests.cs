using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Machines;

public sealed class ErgTargetLimitsSplitTests
{
    [Theory]
    [InlineData(2000, 500, true)]
    [InlineData(2000, 99, false)]
    [InlineData(2000, 2001, false)]
    [InlineData(10000, 199, false)]
    [InlineData(10000, 200, true)]
    public void AllowsSplit_FollowsTheSpecificationForDistances(int meters, int splitMeters, bool allowed)
    {
        Assert.Equal(allowed, ErgTargetLimits.AllowsSplit(new DistanceTarget(Distance.FromMeters(meters)), new DistanceTarget(Distance.FromMeters(splitMeters))));
    }

    [Fact]
    public void AllowsSplit_TwentySecondsIsTheShortestTimeSplit()
    {
        TimeTarget tenMinutes = new(TimeSpan.FromMinutes(10));

        Assert.True(ErgTargetLimits.AllowsSplit(tenMinutes, new TimeTarget(TimeSpan.FromSeconds(20))));
        Assert.False(ErgTargetLimits.AllowsSplit(tenMinutes, new TimeTarget(TimeSpan.FromSeconds(19))));
    }

    [Fact]
    public void AllowsSplit_OfAnotherKind_IsNotAllowed()
    {
        Assert.False(ErgTargetLimits.AllowsSplit(new DistanceTarget(Distance.FromMeters(2000)), new TimeTarget(TimeSpan.FromMinutes(1))));
    }

    [Fact]
    public void AutomaticSplitFor_TwoHoursOnTheBike_NeverGivesMoreThanFiftySplits()
    {
        SegmentTarget split = ErgTargetLimits.AutomaticSplitFor(new TimeTarget(TimeSpan.FromHours(2)), MachineType.BikeErg);

        Assert.Equal(new TimeTarget(TimeSpan.FromMinutes(5)), split);
        Assert.True(ErgTargetLimits.AllowsSplit(new TimeTarget(TimeSpan.FromHours(2)), split));
    }

    [Theory]
    [InlineData(2000, MachineType.RowErg, 500)]
    [InlineData(10000, MachineType.BikeErg, 1000)]
    [InlineData(42195, MachineType.RowErg, 900)]
    [InlineData(100, MachineType.RowErg, 100)]
    public void AutomaticSplitFor_Distances(int meters, MachineType machine, int expected)
    {
        Assert.Equal(new DistanceTarget(Distance.FromMeters(expected)), ErgTargetLimits.AutomaticSplitFor(new DistanceTarget(Distance.FromMeters(meters)), machine));
    }

    [Fact]
    public void AutomaticSplitFor_AShortPiece_IsASingleSplit()
    {
        Assert.Equal(new TimeTarget(TimeSpan.FromSeconds(30)), ErgTargetLimits.AutomaticSplitFor(new TimeTarget(TimeSpan.FromSeconds(30)), MachineType.RowErg));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(1000, false)]
    public void Allows_CaloriesUpTo999(int calories, bool allowed)
    {
        Assert.Equal(allowed, ErgTargetLimits.Allows(MachineType.BikeErg, new CaloriesTarget(calories)));
    }

    [Theory]
    [InlineData(MachineType.RowErg, 60)]
    [InlineData(MachineType.SkiErg, 100)]
    [InlineData(MachineType.BikeErg, 150)]
    public void MaximumStrokeRateOn_IsWhatEachMachineAllows(MachineType machine, int expected)
    {
        Assert.Equal(expected, ErgTargetLimits.MaximumStrokeRateOn(machine));
    }
}
