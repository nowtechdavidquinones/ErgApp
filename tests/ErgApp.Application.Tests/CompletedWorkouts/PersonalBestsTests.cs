using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class PersonalBestsTests
{
    private static readonly DateTimeOffset s_day = new(2026, 11, 1, 18, 0, 0, TimeSpan.Zero);

    private static CompletedWorkout Piece(MachineType machine, SegmentTarget target, int meters, TimeSpan time, int daysLater)
    {
        WorkoutSegment segment = new(machine, target);
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Test", [new WorkoutBlock([segment], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        DateTimeOffset at = s_day.AddDays(daysLater);
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(segment, at, new SegmentMeasurement(Distance.FromMeters(meters), time, 100, 28, 250, null))], at);
    }

    [Fact]
    public void TheBestOfEachTest_IsKeptPerMachine_TheFastestForADistance_TheLongestForATime()
    {
        CompletedWorkout slow2k = Piece(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)), 2000, TimeSpan.FromSeconds(460), 0);
        CompletedWorkout fast2k = Piece(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)), 2000, TimeSpan.FromSeconds(445), 1);
        CompletedWorkout ski2k = Piece(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(2000)), 2000, TimeSpan.FromSeconds(500), 2);
        CompletedWorkout minute = Piece(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(1)), 340, TimeSpan.FromMinutes(1), 3);
        CompletedWorkout odd = Piece(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(1500)), 1500, TimeSpan.FromSeconds(330), 4);

        IReadOnlyList<PersonalBest> bests = PersonalBests.Of([slow2k, fast2k, ski2k, minute, odd]);

        Assert.Equal(3, bests.Count);
        Assert.Equal(fast2k.Id, bests.Single(best => best.Machine == MachineType.RowErg && best.Event.Meters == 2000).WorkoutId);
        Assert.Equal(340, bests.Single(best => best.Event.Time == TimeSpan.FromMinutes(1)).Meters);
        Assert.True(PersonalBests.IsNewBest(fast2k, [slow2k]));
        Assert.False(PersonalBests.IsNewBest(slow2k, [fast2k]));
        Assert.False(PersonalBests.IsNewBest(odd, []));
    }
}
