using ErgApp.Infrastructure.Persistence;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class SqliteDatabaseTests : IDisposable
{
    private readonly TemporaryDatabase _file = new();

    [Fact]
    public async Task OpenAsync_ANewFile_CreatesTheSchemaAtTheCurrentVersion()
    {
        await using SqliteConnection connection = await new SqliteDatabase(_file.Options).OpenAsync(CancellationToken.None);

        Assert.Equal(SqliteSchema.CurrentVersion, await SqliteSchema.ReadVersionAsync(connection, null, CancellationToken.None));
        Assert.Equal(1L, await ScalarAsync(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'completed_workouts';"));
    }

    [Fact]
    public async Task OpenAsync_AnExistingDatabase_KeepsItsData()
    {
        await using (SqliteConnection first = await new SqliteDatabase(_file.Options).OpenAsync(CancellationToken.None))
        {
            await ScalarAsync(first, "INSERT INTO completed_workouts (id, started_at_unix_ms, document) VALUES ('a', 1, '{}');");
        }

        await using SqliteConnection second = await new SqliteDatabase(_file.Options).OpenAsync(CancellationToken.None);

        Assert.Equal(1L, await ScalarAsync(second, "SELECT COUNT(*) FROM completed_workouts;"));
    }

    [Fact]
    public async Task OpenAsync_ADatabaseFromANewerApp_Throws()
    {
        await _file.ExecuteAsync($"PRAGMA user_version = {SqliteSchema.CurrentVersion + 1};");

        await Assert.ThrowsAsync<InvalidOperationException>(() => new SqliteDatabase(_file.Options).OpenAsync(CancellationToken.None));
    }

    public void Dispose()
    {
        _file.Dispose();
    }

    private static async Task<object?> ScalarAsync(SqliteConnection connection, string sql)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }
}
