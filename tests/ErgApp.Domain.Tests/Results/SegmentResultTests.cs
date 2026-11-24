using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Results;

public sealed class SegmentResultTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 18, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Constructor_WithoutSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new SegmentResult(null!, s_start, Measurement(1000, TimeSpan.FromMinutes(4))));
    }

    [Fact]
    public void Constructor_WithoutMeasurement_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new SegmentResult(Segment(MachineType.RowErg), s_start, null!));
    }

    [Fact]
    public void FinishedAt_AddsElapsedTimeToStart()
    {
        SegmentResult result = new(Segment(MachineType.RowErg), s_start, Measurement(1000, TimeSpan.FromMinutes(4)));

        Assert.Equal(s_start.AddMinutes(4), result.FinishedAt);
    }

    [Fact]
    public void AveragePace_OnRowErg_IsPerFiveHundredMeters()
    {
        SegmentResult result = new(Segment(MachineType.RowErg), s_start, Measurement(1000, TimeSpan.FromMinutes(4)));

        Assert.Equal(TimeSpan.FromMinutes(2), result.AveragePace?.Time);
    }

    [Fact]
    public void AveragePace_OnBikeErg_IsPerThousandMeters()
    {
        SegmentResult result = new(Segment(MachineType.BikeErg), s_start, Measurement(2000, TimeSpan.FromMinutes(4)));

        Assert.Equal(TimeSpan.FromMinutes(2), result.AveragePace?.Time);
    }

    private static WorkoutSegment Segment(MachineType machine)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(1000)));
    }

    private static SegmentMeasurement Measurement(int meters, TimeSpan elapsedTime)
    {
        return new SegmentMeasurement(Distance.FromMeters(meters), elapsedTime, 50, 26, 180, null);
    }
}
