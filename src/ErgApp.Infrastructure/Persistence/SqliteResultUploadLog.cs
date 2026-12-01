using ErgApp.Application.Cloud;
using ErgApp.Domain.Results;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Persistence;

/// <summary>What went up to the server, in the same database as the workouts.</summary>
public sealed class SqliteResultUploadLog(SqliteDatabase database) : IResultUploadLog
{
    public async Task<IReadOnlyDictionary<CompletedWorkoutId, ResultUpload>> ListAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT workout_id, state, attempts, next_attempt_unix_ms, problem, uploaded_at_unix_ms, photo_pending, hidden_on_server FROM result_uploads;";
        Dictionary<CompletedWorkoutId, ResultUpload> uploads = [];
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!Guid.TryParse(reader.GetString(0), out Guid id) || id == Guid.Empty || !Enum.IsDefined((UploadState)reader.GetInt32(1)))
            {
                continue;
            }

            CompletedWorkoutId workoutId = new(id);
            uploads[workoutId] = new ResultUpload(
                workoutId,
                (UploadState)reader.GetInt32(1),
                reader.GetInt32(2),
                reader.IsDBNull(3) ? null : DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(3)),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(5)),
                reader.GetInt32(6) != 0,
                reader.GetInt32(7) != 0);
        }

        return uploads;
    }

    public async Task SaveAsync(ResultUpload upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO result_uploads (workout_id, state, attempts, next_attempt_unix_ms, problem, uploaded_at_unix_ms, photo_pending, hidden_on_server)
            VALUES ($id, $state, $attempts, $next, $problem, $uploaded, $photo, $hidden)
            ON CONFLICT (workout_id) DO UPDATE SET state = excluded.state, attempts = excluded.attempts,
                next_attempt_unix_ms = excluded.next_attempt_unix_ms, problem = excluded.problem,
                uploaded_at_unix_ms = excluded.uploaded_at_unix_ms, photo_pending = excluded.photo_pending,
                hidden_on_server = excluded.hidden_on_server;
            """;
        command.Parameters.AddWithValue("$id", upload.WorkoutId.Value.ToString());
        command.Parameters.AddWithValue("$state", (int)upload.State);
        command.Parameters.AddWithValue("$attempts", upload.Attempts);
        command.Parameters.AddWithValue("$next", (object?)upload.NextAttemptAt?.ToUnixTimeMilliseconds() ?? DBNull.Value);
        command.Parameters.AddWithValue("$problem", (object?)upload.Problem ?? DBNull.Value);
        command.Parameters.AddWithValue("$uploaded", (object?)upload.UploadedAt?.ToUnixTimeMilliseconds() ?? DBNull.Value);
        command.Parameters.AddWithValue("$photo", upload.PhotoPending ? 1 : 0);
        command.Parameters.AddWithValue("$hidden", upload.HiddenOnServer ? 1 : 0);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
