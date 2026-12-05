using ErgApp.App.Workout;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class WorkoutScoringFigureTests
{
    [Fact]
    public void IntervalsOfASetDistance_AreScoredByTheirTime()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(100)), TimeSpan.FromSeconds(15));

        Assert.False(WorkoutFormat.IsScoredByWork(Plan(row, new IntervalsScoring())));
    }

    [Fact]
    public void IntervalsOfASetTime_AreScoredByTheirWork()
    {
        WorkoutSegment row = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30));

        Assert.True(WorkoutFormat.IsScoredByWork(Plan(row, new IntervalsScoring())));
    }

    [Fact]
    public void AWorkoutForTime_IsScoredByItsTime_EvenWithTimedSegments()
    {
        WorkoutSegment row = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(1)));

        Assert.False(WorkoutFormat.IsScoredByWork(Plan(row, new ForTimeScoring(TransitionTiming.Included))));
    }

    private static WorkoutPlan Plan(WorkoutSegment segment, WorkoutScoring scoring)
        => new(WorkoutPlanId.New(), "Plan", [new WorkoutBlock([segment], rounds: 2)], scoring);
}
