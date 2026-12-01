using System.Globalization;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Persistence;

internal static class SqliteSchema
{
    private static readonly string[] s_migrations =
    [
        """
        CREATE TABLE completed_workouts (
            id TEXT NOT NULL PRIMARY KEY,
            started_at_unix_ms INTEGER NOT NULL,
            document TEXT NOT NULL
        );
        CREATE INDEX ix_completed_workouts_started_at ON completed_workouts (started_at_unix_ms DESC);
        """,
        """
        CREATE TABLE saved_workouts (
            id TEXT NOT NULL PRIMARY KEY,
            saved_at_unix_ms INTEGER NOT NULL,
            document TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE result_uploads (
            workout_id TEXT NOT NULL PRIMARY KEY,
            state INTEGER NOT NULL,
            attempts INTEGER NOT NULL,
            next_attempt_unix_ms INTEGER NULL,
            problem TEXT NULL,
            uploaded_at_unix_ms INTEGER NULL,
            photo_pending INTEGER NOT NULL
        );
        """,
        """
        CREATE TABLE cloud_cache (
            key TEXT NOT NULL PRIMARY KEY,
            saved_at_unix_ms INTEGER NOT NULL,
            document TEXT NOT NULL
        );
        """,
        """
        ALTER TABLE result_uploads ADD COLUMN hidden_on_server INTEGER NOT NULL DEFAULT 0;
        """,
    ];

    public static int CurrentVersion => s_migrations.Length;

    public static async Task MigrateAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);
        int version = await ReadVersionAsync(connection, transaction, cancellationToken);
        if (version > CurrentVersion)
        {
            throw new InvalidOperationException($"The database has schema version {version}, newer than the {CurrentVersion} this app knows.");
        }

        for (int next = version; next < CurrentVersion; next++)
        {
            await ExecuteAsync(connection, transaction, s_migrations[next], cancellationToken);
        }

        await ExecuteAsync(connection, transaction, string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {CurrentVersion};"), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public static async Task<int> ReadVersionAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        object? version = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(version, CultureInfo.InvariantCulture);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction transaction, string sql, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
