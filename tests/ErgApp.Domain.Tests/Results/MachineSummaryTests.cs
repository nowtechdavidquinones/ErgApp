using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Results;

public sealed class MachineSummaryTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 18, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void From_WithoutResults_Throws()
    {
        Assert.Throws<ArgumentException>(() => MachineSummary.From(MachineType.RowErg, []));
    }

    [Fact]
    public void From_WithResultsOfAnotherMachine_Throws()
    {
        SegmentResult ski = Result(MachineType.SkiErg, s_start, 500, TimeSpan.FromMinutes(2), 30, 200, null);

        Assert.Throws<ArgumentException>(() => MachineSummary.From(MachineType.RowErg, [ski]));
    }

    [Fact]
    public void From_AddsUpDistanceTimeAndCalories()
    {
        MachineSummary summary = MachineSummary.From(MachineType.RowErg, TwoRows());

        Assert.Equal(2, summary.SegmentCount);
        Assert.Equal(Distance.FromMeters(1500), summary.Distance);
        Assert.Equal(TimeSpan.FromMinutes(6), summary.ActiveTime);
        Assert.Equal(75, summary.Calories);
    }

    [Fact]
    public void From_CalculatesPaceFromTotals()
    {
        MachineSummary summary = MachineSummary.From(MachineType.RowErg, TwoRows());

        Assert.Equal(TimeSpan.FromMinutes(2), summary.AveragePace?.Time);
    }

    [Fact]
    public void From_WeightsAveragesByTime()
    {
        MachineSummary summary = MachineSummary.From(MachineType.RowErg, TwoRows());

        Assert.Equal(26, summary.AverageStrokeRate, precision: 6);
        Assert.Equal(200, summary.AverageWatts, precision: 6);
    }

    [Fact]
    public void From_IgnoresSegmentsWithoutHeartRate()
    {
        SegmentResult withHeartRate = Result(MachineType.RowErg, s_start, 500, TimeSpan.FromMinutes(2), 28, 210, 150);
        SegmentResult withoutHeartRate = Result(MachineType.RowErg, s_start.AddMinutes(3), 500, TimeSpan.FromMinutes(2), 28, 210, null);

        MachineSummary summary = MachineSummary.From(MachineType.RowErg, [withHeartRate, withoutHeartRate]);

        Assert.Equal(150, summary.AverageHeartRate);
    }

    [Fact]
    public void From_WithoutAnyHeartRate_HasNoAverageHeartRate()
    {
        MachineSummary summary = MachineSummary.From(MachineType.RowErg, TwoRows());

        Assert.Null(summary.AverageHeartRate);
    }

    [Fact]
    public void SummarizeByMachine_GroupsEveryMachineInOrderOfFirstUse()
    {
        WorkoutSegment ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new("Vueltas", [ski, row, ski, row], TransitionTiming.Included);
        SegmentMeasurement measurement = new(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 28, 200, null);
        SegmentResult[] results =
        [
            new(ski, s_start, measurement),
            new(row, s_start.AddMinutes(3), measurement),
            new(ski, s_start.AddMinutes(6), measurement),
            new(row, s_start.AddMinutes(9), measurement),
        ];
        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, results);

        IReadOnlyList<MachineSummary> summaries = workout.SummarizeByMachine();

        Assert.Equal([MachineType.SkiErg, MachineType.RowErg], summaries.Select(summary => summary.Machine));
        Assert.All(summaries, summary => Assert.Equal(Distance.FromMeters(1000), summary.Distance));
    }

    private static SegmentResult[] TwoRows()
    {
        return
        [
            Result(MachineType.RowErg, s_start, 1000, TimeSpan.FromMinutes(4), 24, 180, null),
            Result(MachineType.RowErg, s_start.AddMinutes(5), 500, TimeSpan.FromMinutes(2), 30, 240, null),
        ];
    }

    private static SegmentResult Result(MachineType machine, DateTimeOffset startedAt, int meters, TimeSpan elapsedTime, int strokeRate, int watts, int? heartRate)
    {
        WorkoutSegment segment = new(machine, new DistanceTarget(Distance.FromMeters(meters)));
        int calories = meters / 20;
        SegmentMeasurement measurement = new(Distance.FromMeters(meters), elapsedTime, calories, strokeRate, watts, heartRate);
        return new SegmentResult(segment, startedAt, measurement);
    }
}
