using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Results;

public sealed class CompletedWorkoutTotalsTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 24, 18, 0, 0, TimeSpan.FromHours(1));
    private static readonly WorkoutSegment s_ski = new(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(1000)));

    [Fact]
    public void ActiveTime_SumsTheTimeOnEachMachine()
    {
        CompletedWorkout workout = SkiThenRowWithTwentySecondTransition(TransitionTiming.Included);

        Assert.Equal(TimeSpan.FromMinutes(6), workout.ActiveTime);
    }

    [Fact]
    public void TransitionTime_IsTheTimeBetweenMachines()
    {
        CompletedWorkout workout = SkiThenRowWithTwentySecondTransition(TransitionTiming.Included);

        Assert.Equal(TimeSpan.FromSeconds(20), workout.TransitionTime);
    }

    [Fact]
    public void ElapsedTime_GoesFromFirstStartToLastFinish()
    {
        CompletedWorkout workout = SkiThenRowWithTwentySecondTransition(TransitionTiming.Excluded);

        Assert.Equal(s_start, workout.StartedAt);
        Assert.Equal(s_start.AddMinutes(6).AddSeconds(20), workout.FinishedAt);
        Assert.Equal(TimeSpan.FromMinutes(6) + TimeSpan.FromSeconds(20), workout.ElapsedTime);
    }

    [Fact]
    public void TotalTime_WithTransitionsIncluded_CountsTheTransitions()
    {
        CompletedWorkout workout = SkiThenRowWithTwentySecondTransition(TransitionTiming.Included);

        Assert.Equal(TimeSpan.FromMinutes(6) + TimeSpan.FromSeconds(20), workout.TotalTime);
    }

    [Fact]
    public void TotalTime_WithTransitionsExcluded_OnlyCountsActiveTime()
    {
        CompletedWorkout workout = SkiThenRowWithTwentySecondTransition(TransitionTiming.Excluded);

        Assert.Equal(TimeSpan.FromMinutes(6), workout.TotalTime);
    }

    [Fact]
    public void TotalDistanceAndCalories_SumEverySegment()
    {
        CompletedWorkout workout = SkiThenRowWithTwentySecondTransition(TransitionTiming.Included);

        Assert.Equal(Distance.FromMeters(1500), workout.TotalDistance);
        Assert.Equal(75, workout.TotalCalories);
    }

    [Fact]
    public void ClockStartedAt_CountsTheTimeBeforeTheFirstStrokeAsTransition()
    {
        WorkoutPlan plan = new("Ski y remo", [s_ski, s_row], TransitionTiming.Included);
        SegmentResult ski = new(s_ski, s_start, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 32, 210, null));
        SegmentResult row = new(s_row, ski.FinishedAt, new SegmentMeasurement(Distance.FromMeters(1000), TimeSpan.FromMinutes(4), 50, 26, 190, null));

        CompletedWorkout workout = new(CompletedWorkoutId.New(), plan, [ski, row], clockStartedAt: s_start.AddSeconds(-10));

        Assert.Equal(s_start.AddSeconds(-10), workout.StartedAt);
        Assert.Equal(TimeSpan.FromSeconds(10), workout.TransitionTime);
        Assert.Equal(TimeSpan.FromMinutes(6) + TimeSpan.FromSeconds(10), workout.TotalTime);
    }

    [Fact]
    public void ClockStartedAt_AfterTheFirstSegment_Throws()
    {
        WorkoutPlan plan = new("Ski", [s_ski], TransitionTiming.Included);
        SegmentResult ski = new(s_ski, s_start, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 32, 210, null));

        Assert.Throws<ArgumentOutOfRangeException>(() => new CompletedWorkout(CompletedWorkoutId.New(), plan, [ski], clockStartedAt: s_start.AddSeconds(1)));
    }

    private static CompletedWorkout SkiThenRowWithTwentySecondTransition(TransitionTiming transitionTiming)
    {
        WorkoutPlan plan = new("Ski y remo", [s_ski, s_row], transitionTiming);
        SegmentResult ski = new(s_ski, s_start, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 32, 210, null));
        SegmentResult row = new(s_row, ski.FinishedAt.AddSeconds(20), new SegmentMeasurement(Distance.FromMeters(1000), TimeSpan.FromMinutes(4), 50, 26, 190, null));
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [ski, row]);
    }
}
