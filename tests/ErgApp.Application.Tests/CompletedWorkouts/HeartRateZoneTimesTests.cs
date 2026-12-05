using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class HeartRateZoneTimesTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 5, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EachSecondOfPulse_CountsInItsZone_AgainstTheMaximum()
    {
        // Maximum 200: 110 is zone 1 (55 %), 150 zone 3 (75 %), 185 zone 5 (92.5 %).
        CompletedWorkout workout = WithPulse([.. Enumerable.Repeat<int?>(110, 10), .. Enumerable.Repeat<int?>(150, 20), .. Enumerable.Repeat<int?>(185, 5)]);

        IReadOnlyList<TimeSpan> times = HeartRateZoneTimes.Of(workout, 200);

        Assert.Equal([TimeSpan.FromSeconds(10), TimeSpan.Zero, TimeSpan.FromSeconds(20), TimeSpan.Zero, TimeSpan.FromSeconds(5)], times);
    }

    [Fact]
    public void WithoutPulse_OrWithoutASensibleMaximum_ThereIsNothingToShow()
    {
        Assert.Empty(HeartRateZoneTimes.Of(WithPulse([null, null, null]), 190));
        Assert.Empty(HeartRateZoneTimes.Of(WithPulse([150, 150, 150]), 90));
    }

    [Fact]
    public void ALostSignal_CountsOnlyAFewSeconds_NotTheWholeGap()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(1000)));
        StrokeTrace trace = new([new TracePoint(TimeSpan.Zero, 0, 200, 28, 150), new TracePoint(TimeSpan.FromSeconds(60), 250, 200, 28, 150)]);
        SegmentResult result = new(row, s_start, new SegmentMeasurement(Distance.FromMeters(1000), TimeSpan.FromSeconds(61), 50, 28, 200, 150)) { Trace = trace };
        CompletedWorkout workout = new(CompletedWorkoutId.New(), new WorkoutPlan(WorkoutPlanId.New(), "1000", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included)), [result], s_start);

        IReadOnlyList<TimeSpan> times = HeartRateZoneTimes.Of(workout, 200);

        Assert.Equal(HeartRateZoneTimes.LongestStep + TimeSpan.FromSeconds(1), times[2]);
    }

    private static CompletedWorkout WithPulse(int?[] pulse)
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        StrokeTrace trace = new(pulse.Select((heartRate, second) => new TracePoint(TimeSpan.FromSeconds(second), second * 4, 200, 28, heartRate)));
        SegmentResult result = new(row, s_start, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(pulse.Length), 20, 28, 200, 150)) { Trace = trace };
        return new CompletedWorkout(CompletedWorkoutId.New(), new WorkoutPlan(WorkoutPlanId.New(), "500", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included)), [result], s_start);
    }
}
