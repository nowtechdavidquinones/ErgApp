using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class LiveTableViewModelTests
{
    public LiveTableViewModelTests() => TestCulture.Use();

    [Fact]
    public void ARow_PerSegment_AndClearingEmptiesIt()
    {
        WorkoutPlan plan = new(
            WorkoutPlanId.New(),
            "Ski and row",
            [new WorkoutBlock([new WorkoutSegment(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500))), new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)))], rounds: 3)],
            new ForTimeScoring(TransitionTiming.Included));
        LiveTableViewModel table = new();

        table.Start(plan);
        table.Show(progress: null, plan.SegmentAt(1));

        Assert.Equal(6, table.Rows.Count);

        table.Clear();
        table.Show(progress: null, plan.SegmentAt(1));
        Assert.Empty(table.Rows);
    }
}
