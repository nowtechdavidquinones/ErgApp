using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.CompletedWorkouts;

public sealed class AddManualResultTests
{
    private static readonly DateTimeOffset s_finished = new(2026, 11, 27, 19, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public async Task ExecuteAsync_SavesAOneSegmentWorkoutMarkedAsTypedInWithItsPhoto()
    {
        FakeCompletedWorkoutRepository repository = new();
        ManualResult result = new(MachineType.RowErg, Distance.FromMeters(2000), TimeSpan.FromMinutes(7.5), s_finished, Calories: 120, AverageStrokeRate: 28, PhotoFileName: "pm5.jpg");

        CompletedWorkout workout = await new AddManualResult(repository).ExecuteAsync(result, "Resultado a mano", CancellationToken.None);

        Assert.Same(workout, Assert.Single(repository.Saved));
        Assert.True(workout.IsManualEntry);
        Assert.Equal("pm5.jpg", workout.PhotoFileName);
        Assert.Equal(s_finished, workout.FinishedAt);
        Assert.Equal(TimeSpan.FromMinutes(7.5), workout.Score.Time);
        Assert.True(workout.IsFinished);
    }

    [Fact]
    public async Task ForAWodOfOnePiece_ItKeepsTheWodsPlanAndLink_AndNeedsThePhotoAndTheWodsFigure()
    {
        FakeCompletedWorkoutRepository repository = new();
        WorkoutPlan twoK = Plan(new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000))));
        WodLink wod = new(Guid.NewGuid(), Guid.NewGuid(), "2000 m");
        ManualResult typed = new(MachineType.RowErg, Distance.FromMeters(2000), TimeSpan.FromSeconds(431.2), s_finished, PhotoFileName: "pm5.jpg");

        CompletedWorkout workout = await new AddManualResult(repository).ExecuteForWodAsync(typed, twoK, wod, scaled: true, CancellationToken.None);

        Assert.Same(twoK, workout.Plan);
        Assert.Equal((wod, true, true), (workout.Wod, workout.IsScaled, workout.IsManualEntry));
        Assert.Equal(ManualWodProblem.PhotoMissing, ManualWod.Check(twoK, typed with { PhotoFileName = null }));
        Assert.Equal(ManualWodProblem.OtherDistance, ManualWod.Check(twoK, typed with { Distance = Distance.FromMeters(1990) }));
        Assert.Equal(ManualWodProblem.NotTypeable, ManualWod.Check(twoK, typed with { Machine = MachineType.SkiErg }));
    }

    [Fact]
    public void OnlyASinglePieceOnOneMachine_TakesAResultTypedInByHand()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan twentyMinutes = Plan(new WorkoutSegment(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(20))));
        WorkoutPlan fiftyCalories = Plan(new WorkoutSegment(MachineType.SkiErg, new CaloriesTarget(50)));
        WorkoutPlan twoMachines = Plan(row, new WorkoutSegment(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(500))));
        WorkoutPlan rounds = new(WorkoutPlanId.New(), "3 x 500", [new WorkoutBlock([row], rounds: 3)], new ForTimeScoring(TransitionTiming.Included));

        Assert.True(ManualWod.TakesTypedResult(twentyMinutes));
        Assert.True(ManualWod.TakesTypedResult(fiftyCalories));
        Assert.False(ManualWod.TakesTypedResult(twoMachines));
        Assert.False(ManualWod.TakesTypedResult(rounds));
        Assert.Equal(ManualWodProblem.OtherTime, ManualWod.Check(twentyMinutes, new ManualResult(MachineType.BikeErg, Distance.FromMeters(9000), TimeSpan.FromMinutes(19), s_finished, PhotoFileName: "pm5.jpg")));
    }

    private static WorkoutPlan Plan(params WorkoutSegment[] segments)
        => new(WorkoutPlanId.New(), "WOD", [new WorkoutBlock(segments, rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
}
