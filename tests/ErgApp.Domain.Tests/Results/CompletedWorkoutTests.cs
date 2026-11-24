using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Results;

public sealed class CompletedWorkoutTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 18, 0, 0, TimeSpan.FromHours(1));
    private static readonly WorkoutSegment s_ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutPlan s_plan = new("Ski y remo", [s_ski, s_row], TransitionTiming.Included);

    [Fact]
    public void Constructor_WithDefaultId_Throws()
    {
        SegmentResult[] results = [Result(s_ski, s_start), Result(s_row, s_start.AddMinutes(3))];

        Assert.Throws<ArgumentException>(() => new CompletedWorkout(default, s_plan, results));
    }

    [Fact]
    public void Constructor_WithMissingResult_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CompletedWorkout(CompletedWorkoutId.New(), s_plan, [Result(s_ski, s_start)]));
    }

    [Fact]
    public void Constructor_WithResultsInWrongOrder_Throws()
    {
        SegmentResult[] results = [Result(s_row, s_start), Result(s_ski, s_start.AddMinutes(3))];

        Assert.Throws<ArgumentException>(() => new CompletedWorkout(CompletedWorkoutId.New(), s_plan, results));
    }

    [Fact]
    public void Constructor_WithOverlappingResults_Throws()
    {
        SegmentResult[] results = [Result(s_ski, s_start), Result(s_row, s_start.AddMinutes(1))];

        Assert.Throws<ArgumentException>(() => new CompletedWorkout(CompletedWorkoutId.New(), s_plan, results));
    }

    [Fact]
    public void Constructor_WithMatchingResults_KeepsThem()
    {
        SegmentResult[] results = [Result(s_ski, s_start), Result(s_row, s_start.AddMinutes(3))];

        CompletedWorkout workout = new(CompletedWorkoutId.New(), s_plan, results);

        Assert.Equal(results, workout.Results);
    }

    private static SegmentResult Result(WorkoutSegment segment, DateTimeOffset startedAt)
    {
        SegmentMeasurement measurement = new(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 30, 200, null);
        return new SegmentResult(segment, startedAt, measurement);
    }
}
