using ErgApp.Domain.Results;
using ErgApp.Infrastructure.Persistence;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class SqliteCompletedWorkoutRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset s_morning = new(2026, 11, 24, 8, 0, 0, TimeSpan.FromHours(1));

    private readonly TemporaryDatabase _file = new();
    private readonly FakeLogger<SqliteCompletedWorkoutRepository> _logger = new();
    private readonly SqliteCompletedWorkoutRepository _repository;

    public SqliteCompletedWorkoutRepositoryTests()
    {
        _repository = new SqliteCompletedWorkoutRepository(new SqliteDatabase(_file.Options), _logger);
    }

    [Fact]
    public async Task FindAsync_ReturnsASavedWorkout()
    {
        CompletedWorkout workout = StoredWorkouts.ForTime(s_morning);
        await _repository.SaveAsync(workout, CancellationToken.None);

        CompletedWorkout? found = await _repository.FindAsync(workout.Id, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(CompletedWorkoutSerializer.Serialize(workout), CompletedWorkoutSerializer.Serialize(found));
    }

    [Fact]
    public async Task FindAsync_WithAnUnknownId_ReturnsNothing()
    {
        Assert.Null(await _repository.FindAsync(CompletedWorkoutId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task FindAsync_AfterReopeningTheDatabase_StillFindsTheWorkout()
    {
        CompletedWorkout workout = StoredWorkouts.AmrapCutInTheBike(s_morning);
        await _repository.SaveAsync(workout, CancellationToken.None);
        SqliteCompletedWorkoutRepository reopened = new(new SqliteDatabase(_file.Options), _logger);

        CompletedWorkout? found = await reopened.FindAsync(workout.Id, CancellationToken.None);

        Assert.Equal(workout.Score, found?.Score);
    }

    [Fact]
    public async Task ListAsync_ReturnsTheNewestFirst()
    {
        CompletedWorkout morning = StoredWorkouts.ForTime(s_morning);
        CompletedWorkout evening = StoredWorkouts.AmrapCutInTheBike(s_morning.AddHours(10));
        await _repository.SaveAsync(morning, CancellationToken.None);
        await _repository.SaveAsync(evening, CancellationToken.None);

        IReadOnlyList<CompletedWorkout> workouts = await _repository.ListAsync(CancellationToken.None);

        Assert.Equal([evening.Id, morning.Id], workouts.Select(workout => workout.Id));
    }

    [Fact]
    public async Task DeleteAsync_RemovesOnlyThatWorkout()
    {
        CompletedWorkout kept = StoredWorkouts.ForTime(s_morning);
        CompletedWorkout discarded = StoredWorkouts.InterruptedAfterTwoSegments(s_morning.AddHours(1));
        await _repository.SaveAsync(kept, CancellationToken.None);
        await _repository.SaveAsync(discarded, CancellationToken.None);

        await _repository.DeleteAsync(discarded.Id, CancellationToken.None);

        Assert.Equal([kept.Id], (await _repository.ListAsync(CancellationToken.None)).Select(workout => workout.Id));
    }

    [Fact]
    public async Task SaveAsync_TheSameWorkoutTwice_KeepsOneCopy()
    {
        CompletedWorkout workout = StoredWorkouts.ForTime(s_morning);
        await _repository.SaveAsync(workout, CancellationToken.None);
        await _repository.SaveAsync(workout, CancellationToken.None);

        Assert.Single(await _repository.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ListAsync_WithAnUnreadableWorkout_SkipsItAndLogsIt()
    {
        CompletedWorkout readable = StoredWorkouts.ForTime(s_morning);
        await _repository.SaveAsync(readable, CancellationToken.None);
        await _file.ExecuteAsync("INSERT INTO completed_workouts (id, started_at_unix_ms, document) VALUES ('broken', 0, 'not json');");

        IReadOnlyList<CompletedWorkout> workouts = await _repository.ListAsync(CancellationToken.None);

        Assert.Equal([readable.Id], workouts.Select(workout => workout.Id));
        Assert.Equal(LogLevel.Error, _logger.LatestRecord.Level);
        Assert.Contains("broken", _logger.LatestRecord.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_WhenCancelled_DoesNotSave()
    {
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _repository.SaveAsync(StoredWorkouts.ForTime(s_morning), cancelled.Token));
        Assert.Empty(await _repository.ListAsync(CancellationToken.None));
    }

    public void Dispose()
    {
        _file.Dispose();
    }
}
