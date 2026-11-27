using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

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
}
