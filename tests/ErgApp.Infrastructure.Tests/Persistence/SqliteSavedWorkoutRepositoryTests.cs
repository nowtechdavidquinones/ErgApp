using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Persistence;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class SqliteSavedWorkoutRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset s_morning = new(2026, 11, 30, 8, 0, 0, TimeSpan.FromHours(1));

    private readonly TemporaryDatabase _file = new();
    private readonly FakeLogger<SqliteSavedWorkoutRepository> _logger = new();
    private readonly SqliteSavedWorkoutRepository _repository;

    public SqliteSavedWorkoutRepositoryTests()
    {
        _repository = new SqliteSavedWorkoutRepository(new SqliteDatabase(_file.Options), _logger);
    }

    [Fact]
    public async Task FindAsync_AfterReopeningTheDatabase_ReturnsTheSameWorkout()
    {
        SavedWorkout workout = new(StoredWorkouts.LongBikeWithSplitsCadenceAndDetails(s_morning).Plan, s_morning, IsFavorite: true);
        await _repository.SaveAsync(workout, CancellationToken.None);
        SqliteSavedWorkoutRepository reopened = new(new SqliteDatabase(_file.Options), _logger);

        SavedWorkout? found = await reopened.FindAsync(workout.Id, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(SavedWorkoutSerializer.Serialize(workout), SavedWorkoutSerializer.Serialize(found));
    }

    [Fact]
    public async Task SaveAsync_TheSameWorkoutAgain_ReplacesIt()
    {
        WorkoutPlan plan = StoredWorkouts.ForTime(s_morning).Plan;
        await _repository.SaveAsync(new SavedWorkout(plan, s_morning), CancellationToken.None);
        WorkoutPlan renamed = new(plan.Id, "Chipper corto", plan.Blocks, plan.Scoring);

        await _repository.SaveAsync(new SavedWorkout(renamed, s_morning.AddHours(1)), CancellationToken.None);

        SavedWorkout only = Assert.Single(await _repository.ListAsync(CancellationToken.None));
        Assert.Equal("Chipper corto", only.Plan.Name);
    }

    [Fact]
    public async Task ListAsync_KeepsEveryKindOfWorkout()
    {
        await _repository.SaveAsync(new SavedWorkout(StoredWorkouts.ForTime(s_morning).Plan, s_morning), CancellationToken.None);
        await _repository.SaveAsync(new SavedWorkout(StoredWorkouts.AmrapCutInTheBike(s_morning).Plan, s_morning.AddMinutes(1)), CancellationToken.None);
        await _repository.SaveAsync(new SavedWorkout(StoredWorkouts.ThirtyThirtyIntervals(s_morning).Plan, s_morning.AddMinutes(2)), CancellationToken.None);

        IReadOnlyList<SavedWorkout> saved = await _repository.ListAsync(CancellationToken.None);

        Assert.Equal(["30/30", "AMRAP 12", "Chipper"], saved.Select(workout => workout.Plan.Name));
    }

    [Fact]
    public async Task DeleteAsync_RemovesIt()
    {
        SavedWorkout workout = new(StoredWorkouts.ForTime(s_morning).Plan, s_morning);
        await _repository.SaveAsync(workout, CancellationToken.None);

        await _repository.DeleteAsync(workout.Id, CancellationToken.None);

        Assert.Null(await _repository.FindAsync(workout.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ListAsync_SkipsAWorkoutThatCannotBeRead()
    {
        await _repository.SaveAsync(new SavedWorkout(StoredWorkouts.ForTime(s_morning).Plan, s_morning), CancellationToken.None);
        await _file.ExecuteAsync("INSERT INTO saved_workouts (id, saved_at_unix_ms, document) VALUES ('broken', 0, '{\"version\":99}');");

        IReadOnlyList<SavedWorkout> saved = await _repository.ListAsync(CancellationToken.None);

        Assert.Single(saved);
        Assert.Equal(LogLevel.Error, _logger.LatestRecord.Level);
    }

    public void Dispose() => _file.Dispose();
}
