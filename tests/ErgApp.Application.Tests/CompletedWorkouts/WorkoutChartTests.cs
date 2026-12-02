using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class WorkoutChartTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Segments_AreLaidOutInTime_WithTheRestsAsGaps_AndTheStationsOffTheMachinesWithoutWatts()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutSegment run = new(new ManualActivity("Correr", Movements.Run), new DistanceTarget(Distance.FromMeters(400)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Remo y carrera", [new WorkoutBlock([row, run, row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout done = new(CompletedWorkoutId.New(), plan,
        [
            new SegmentResult(row, s_start, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(100), 30, 30, 260, 150)),
            new SegmentResult(run, s_start.AddSeconds(110), SegmentMeasurement.ForManualActivity(TimeSpan.FromSeconds(90))),
            new SegmentResult(row, s_start.AddSeconds(210), new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(105), 28, 28, 230, 170)),
        ], s_start);

        WorkoutChart chart = WorkoutChart.Of(done);

        Assert.True(chart.HasData);
        Assert.Equal([TimeSpan.Zero, TimeSpan.FromSeconds(110), TimeSpan.FromSeconds(210)], chart.Bars.Select(bar => bar.Start));
        Assert.Equal([260, null, 230], chart.Bars.Select(bar => bar.Watts));
        Assert.Equal((TimeSpan.FromSeconds(315), 260, 170, 150), (chart.Duration, chart.MaximumWatts, chart.MaximumHeartRate, chart.MinimumHeartRate));
    }

    [Fact]
    public void ASingleLongPieceWithSplits_IsDrawnSplitBySplit()
    {
        WorkoutSegment piece = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000))) { Split = new DistanceTarget(Distance.FromMeters(500)) };
        WorkoutPlan plan = new(WorkoutPlanId.New(), "2k", [new WorkoutBlock([piece], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measured = new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromSeconds(420), 120, 28, 240, 160)
        {
            Splits = [.. Enumerable.Range(1, 4).Select(split => new SplitMeasurement(split, Distance.FromMeters(500), TimeSpan.FromSeconds(105), 28, 230 + (split * 5), 30, 150 + split))],
        };

        WorkoutChart chart = WorkoutChart.Of(new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(piece, s_start, measured)], s_start));

        Assert.Equal(4, chart.Bars.Count);
        Assert.Equal(TimeSpan.FromSeconds(315), chart.Bars[^1].Start);
        Assert.Equal((250, 154), (chart.MaximumWatts, chart.MaximumHeartRate));
    }

    [Fact]
    public void AResultTypedInByHand_WithoutWattsOrPulse_HasNothingToDraw()
    {
        WorkoutSegment run = new(new ManualActivity("Correr", Movements.Run), new DistanceTarget(Distance.FromMeters(400)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Carrera", [new WorkoutBlock([run], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));

        WorkoutChart chart = WorkoutChart.Of(new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(run, s_start, SegmentMeasurement.ForManualActivity(TimeSpan.FromSeconds(90)))], s_start));

        Assert.False(chart.HasData);
    }
}
