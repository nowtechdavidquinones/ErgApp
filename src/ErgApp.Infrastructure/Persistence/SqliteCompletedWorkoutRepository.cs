using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace ErgApp.Infrastructure.Persistence;

public sealed partial class SqliteCompletedWorkoutRepository(SqliteDatabase database, ILogger<SqliteCompletedWorkoutRepository> logger)
    : ICompletedWorkoutRepository
{
    public async Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workout);

        string document = CompletedWorkoutSerializer.Serialize(workout);
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO completed_workouts (id, started_at_unix_ms, document)
            VALUES ($id, $startedAt, $document)
            ON CONFLICT (id) DO UPDATE SET started_at_unix_ms = excluded.started_at_unix_ms, document = excluded.document;
            """;
        command.Parameters.AddWithValue("$id", workout.Id.ToString());
        command.Parameters.AddWithValue("$startedAt", workout.StartedAt.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$document", document);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM completed_workouts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<CompletedWorkout?> FindAsync(CompletedWorkoutId id, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, document FROM completed_workouts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        IReadOnlyList<CompletedWorkout> found = await ReadAsync(command, cancellationToken);
        return found.Count == 0 ? null : found[0];
    }

    public async Task<IReadOnlyList<CompletedWorkout>> ListAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, document FROM completed_workouts ORDER BY started_at_unix_ms DESC;";

        return await ReadAsync(command, cancellationToken);
    }

    private async Task<IReadOnlyList<CompletedWorkout>> ReadAsync(SqliteCommand command, CancellationToken cancellationToken)
    {
        List<CompletedWorkout> workouts = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string id = reader.GetString(0);
            try
            {
                workouts.Add(CompletedWorkoutSerializer.Deserialize(reader.GetString(1)));
            }
            catch (InvalidWorkoutDocumentException exception)
            {
                LogUnreadableWorkout(logger, id, exception);
            }
        }

        return workouts;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Skipped the stored workout {WorkoutId} because it cannot be read.")]
    private static partial void LogUnreadableWorkout(ILogger logger, string workoutId, Exception exception);
}
