using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class TrainingVolumeTests
{
    [Fact]
    public void EachWeek_AddsUpItsWorkouts_AndEmptyWeeksAreThereToo()
    {
        DateOnly today = new(2026, 12, 5); // a Saturday
        CompletedWorkout[] workouts =
        [
            Rowed(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero), 2000, 420),
            Rowed(new DateTimeOffset(2026, 12, 4, 18, 0, 0, TimeSpan.Zero), 5000, 1260),
            Rowed(new DateTimeOffset(2026, 11, 18, 18, 0, 0, TimeSpan.Zero), 1000, 200),
            Rowed(new DateTimeOffset(2026, 9, 1, 18, 0, 0, TimeSpan.Zero), 9000, 2000),
        ];

        IReadOnlyList<TrainingWeek> weeks = TrainingVolume.Weekly(workouts, today, 4, TimeZoneInfo.Utc);

        Assert.Equal([new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 30)], weeks.Select(week => week.Monday));
        Assert.Equal([0, 1000, 0, 7000], weeks.Select(week => week.Meters));
        Assert.Equal(2, weeks[^1].Workouts);
        Assert.Equal(TimeSpan.FromSeconds(1680), weeks[^1].Time);
    }

    [Fact]
    public void ATest_DoneSeveralTimes_ShowsEveryAttemptInOrder()
    {
        CompletedWorkout[] workouts =
        [
            Rowed(new DateTimeOffset(2026, 10, 1, 18, 0, 0, TimeSpan.Zero), 2000, 440),
            Rowed(new DateTimeOffset(2026, 8, 1, 18, 0, 0, TimeSpan.Zero), 2000, 450),
            Rowed(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero), 2000, 425),
            Rowed(new DateTimeOffset(2026, 12, 2, 18, 0, 0, TimeSpan.Zero), 5000, 1200),
        ];

        IReadOnlyList<PersonalBest> attempts = PersonalBests.Attempts(workouts, MachineType.RowErg, new BenchmarkEvent(2000, TimeSpan.Zero));

        Assert.Equal([450, 440, 425], attempts.Select(attempt => (int)attempt.Time.TotalSeconds));
    }

    private static CompletedWorkout Rowed(DateTimeOffset at, int meters, int seconds)
    {
        WorkoutSegment segment = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(meters)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), $"{meters} m", [new WorkoutBlock([segment], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentResult result = new(segment, at.AddSeconds(seconds), new SegmentMeasurement(Distance.FromMeters(meters), TimeSpan.FromSeconds(seconds), meters / 10, 28, 220, null));
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [result], at);
    }
}
