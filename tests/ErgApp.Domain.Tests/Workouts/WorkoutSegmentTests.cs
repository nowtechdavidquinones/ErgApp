using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class WorkoutSegmentTests
{
    private static readonly SegmentTarget s_fiveHundredMeters = new DistanceTarget(Distance.FromMeters(500));

    [Fact]
    public void Constructor_WithoutTarget_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new WorkoutSegment(MachineType.RowErg, null!));
    }

    [Fact]
    public void Constructor_WithUnknownMachine_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSegment((MachineType)99, s_fiveHundredMeters));
    }

    [Fact]
    public void Constructor_KeepsMachineAndTarget()
    {
        WorkoutSegment segment = new(MachineType.SkiErg, s_fiveHundredMeters);

        Assert.Equal(MachineType.SkiErg, segment.Machine);
        Assert.Equal(s_fiveHundredMeters, segment.Target);
    }
}
