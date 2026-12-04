using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class WorkoutChartTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly int[] s_splitWatts = [230, 240, 245, 260];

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
    public void WithTheTraceSecondBySecond_TheChartHasLinesInWorkoutTime()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "2 x 500", [new WorkoutBlock([row], rounds: 2)], new ForTimeScoring(TransitionTiming.Included));
        StrokeTrace trace = new(Enumerable.Range(0, 100).Select(second => new TracePoint(TimeSpan.FromSeconds(second), second * 5, 250 + (second % 10), 30, 160)));
        CompletedWorkout done = new(CompletedWorkoutId.New(), plan,
        [
            new SegmentResult(row, s_start, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(100), 30, 30, 255, 160)) { Trace = trace },
            new SegmentResult(row, s_start.AddSeconds(160), new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(100), 30, 30, 255, 165)) { Trace = trace },
        ], s_start);

        WorkoutChart chart = WorkoutChart.Of(done);

        Assert.True(chart.HasLines);
        Assert.Equal(200, chart.Samples.Count);
        Assert.Equal(TimeSpan.FromSeconds(160), chart.Samples[100].At);
        Assert.Equal(259, chart.MaximumWatts);
    }

    [Fact]
    public void OfASegment_WithItsTrace_IsItsOwnWattsAndPulseFromItsStart()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(300)), TimeSpan.FromMinutes(1));
        StrokeTrace trace = new(Enumerable.Range(0, 65).Select(second => new TracePoint(TimeSpan.FromSeconds(second), second * 5, 240 + (second % 7), 29, 150)));
        SegmentResult result = new(row, s_start.AddMinutes(5), new SegmentMeasurement(Distance.FromMeters(300), TimeSpan.FromSeconds(65.5), 20, 29, 245, 150)) { Trace = trace };

        WorkoutChart chart = WorkoutChart.OfSegment(result);

        Assert.True(chart.HasLines);
        Assert.Equal(TimeSpan.FromSeconds(65.5), chart.Duration);
        Assert.Equal(TimeSpan.Zero, chart.Samples[0].At);
        Assert.Equal(245, chart.AverageWatts);
    }

    [Fact]
    public void OfASegment_WithoutATrace_IsEmpty()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(300)));
        SegmentResult result = new(row, s_start, new SegmentMeasurement(Distance.FromMeters(300), TimeSpan.FromSeconds(65.5), 20, 29, 245, 150));

        Assert.False(WorkoutChart.OfSegment(result).HasData);
    }

    [Fact]
    public void ASinglePieceWithoutSplitsOrTrace_HasNothingToCompare_SoNoChart()
    {
        WorkoutSegment piece = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "2k", [new WorkoutBlock([piece], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));

        WorkoutChart chart = WorkoutChart.Of(new CompletedWorkout(CompletedWorkoutId.New(), plan,
            [new SegmentResult(piece, s_start, new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromSeconds(420), 120, 28, 240, 160))], s_start));

        Assert.False(chart.HasData);
    }

    [Fact]
    public void TheWattsAxis_StartsUnderTheEffort_NotAtZero_SoASteadyPieceIsNotAFullBlock()
    {
        WorkoutSegment piece = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000))) { Split = new DistanceTarget(Distance.FromMeters(500)) };
        WorkoutPlan plan = new(WorkoutPlanId.New(), "2k", [new WorkoutBlock([piece], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measured = new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromSeconds(420), 120, 28, 240, 160)
        {
            Splits = [.. s_splitWatts.Select((watts, index) => new SplitMeasurement(index + 1, Distance.FromMeters(500), TimeSpan.FromSeconds(index == 3 ? 120 : 100), 28, watts, 30, 150))],
        };

        WorkoutChart chart = WorkoutChart.Of(new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(piece, s_start, measured)], s_start));

        Assert.True(chart.HasData);
        Assert.Equal(new ChartScale(200, 280, 20), chart.WattsScale);
        Assert.Equal([200, 220, 240, 260, 280], chart.WattsScale.Ticks);
        Assert.Equal(245, chart.AverageWatts);
        Assert.Equal(0.5, chart.WattsScale.Fraction(240));
        Assert.Equal(0, chart.WattsScale.Fraction(100));
    }

    [Theory]
    [InlineData(250, 250, 250, 255, 5)]
    [InlineData(0, 3, 0, 5, 5)]
    [InlineData(90, 610, 0, 800, 200)]
    public void AScale_IsRound_AndHoldsBothEnds(int lowest, int highest, int low, int high, int step)
        => Assert.Equal(new ChartScale(low, high, step), ChartScale.Around(lowest, highest));

    [Fact]
    public void AResultTypedInByHand_WithoutWattsOrPulse_HasNothingToDraw()
    {
        WorkoutSegment run = new(new ManualActivity("Correr", Movements.Run), new DistanceTarget(Distance.FromMeters(400)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Carrera", [new WorkoutBlock([run], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));

        WorkoutChart chart = WorkoutChart.Of(new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(run, s_start, SegmentMeasurement.ForManualActivity(TimeSpan.FromSeconds(90)))], s_start));

        Assert.False(chart.HasData);
    }
}
