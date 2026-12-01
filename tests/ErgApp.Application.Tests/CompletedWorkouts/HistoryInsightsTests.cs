using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class HistoryInsightsTests
{
    private static readonly DateOnly s_today = new(2026, 12, 1);

    private static CompletedWorkout Done(WorkoutPlan plan, int seconds, int daysAgo)
    {
        WorkoutSegment segment = plan.Segments[0];
        DateTimeOffset at = new DateTimeOffset(s_today.ToDateTime(new TimeOnly(18, 0)), TimeSpan.Zero).AddDays(-daysAgo);
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(segment, at, new SegmentMeasurement(Distance.FromMeters(2000), TimeSpan.FromSeconds(seconds), 100, 28, 250, null))], at);
    }

    private static WorkoutPlan TwoK(string name = "2k") => new(WorkoutPlanId.New(), name, [new WorkoutBlock([new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)))], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));

    [Fact]
    public void TheStreak_CountsDaysInARow_UpToTodayOrYesterday()
    {
        Assert.Equal(3, HistoryInsights.Streak([s_today, s_today.AddDays(-1), s_today.AddDays(-2), s_today.AddDays(-4)], s_today));
        Assert.Equal(2, HistoryInsights.Streak([s_today.AddDays(-1), s_today.AddDays(-2)], s_today));
        Assert.Equal(0, HistoryInsights.Streak([s_today.AddDays(-3)], s_today));
    }

    [Fact]
    public void TheSameWorkout_IsFoundByPlanOrBySegments_WithTheBestMarked_AndTheChangeFromTheTimeBefore()
    {
        WorkoutPlan plan = TwoK();
        CompletedWorkout first = Done(plan, 460, 10);
        CompletedWorkout second = Done(plan, 450, 5);
        CompletedWorkout copy = Done(TwoK("2k (copia)"), 455, 1);
        CompletedWorkout other = Done(new WorkoutPlan(WorkoutPlanId.New(), "5k", [new WorkoutBlock([new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(5000)))], rounds: 1)], new ForTimeScoring(TransitionTiming.Included)), 1200, 2);

        IReadOnlyList<Attempt> attempts = HistoryInsights.SameWorkout(copy, [first, second, other]);

        Assert.Equal([first.Id, second.Id, copy.Id], attempts.Select(attempt => attempt.Workout.Id));
        Assert.True(attempts[1].IsBest);
        Assert.Equal([null, TimeSpan.FromSeconds(-10), TimeSpan.FromSeconds(5)], attempts.Select(attempt => attempt.ChangeFromPrevious));
    }
}
