using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace ErgApp.Infrastructure.Persistence;

public sealed partial class SqliteSavedWorkoutRepository(SqliteDatabase database, ILogger<SqliteSavedWorkoutRepository> logger)
    : ISavedWorkoutRepository
{
    public async Task SaveAsync(SavedWorkout workout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workout);

        string document = SavedWorkoutSerializer.Serialize(workout);
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO saved_workouts (id, saved_at_unix_ms, document)
            VALUES ($id, $savedAt, $document)
            ON CONFLICT (id) DO UPDATE SET saved_at_unix_ms = excluded.saved_at_unix_ms, document = excluded.document;
            """;
        command.Parameters.AddWithValue("$id", workout.Id.ToString());
        command.Parameters.AddWithValue("$savedAt", workout.SavedAt.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$document", document);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<SavedWorkout?> FindAsync(WorkoutPlanId id, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, document FROM saved_workouts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        IReadOnlyList<SavedWorkout> found = await ReadAsync(command, cancellationToken);
        return found.Count == 0 ? null : found[0];
    }

    public async Task<IReadOnlyList<SavedWorkout>> ListAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, document FROM saved_workouts ORDER BY saved_at_unix_ms DESC;";

        return await ReadAsync(command, cancellationToken);
    }

    public async Task DeleteAsync(WorkoutPlanId id, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM saved_workouts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<SavedWorkout>> ReadAsync(SqliteCommand command, CancellationToken cancellationToken)
    {
        List<SavedWorkout> workouts = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            string id = reader.GetString(0);
            try
            {
                workouts.Add(SavedWorkoutSerializer.Deserialize(reader.GetString(1)));
            }
            catch (InvalidWorkoutDocumentException exception)
            {
                LogUnreadableWorkout(logger, id, exception);
            }
        }

        return workouts;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Skipped the saved workout {WorkoutId} because it cannot be read.")]
    private static partial void LogUnreadableWorkout(ILogger logger, string workoutId, Exception exception);
}
