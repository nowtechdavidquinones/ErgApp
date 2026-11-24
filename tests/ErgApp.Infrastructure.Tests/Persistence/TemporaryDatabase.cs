using ErgApp.Infrastructure.Persistence;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Tests.Persistence;

internal sealed class TemporaryDatabase : IDisposable
{
    public TemporaryDatabase()
    {
        Options = new SqliteDatabaseOptions(Path.Combine(Path.GetTempPath(), $"ergapp-test-{Guid.NewGuid():N}.db"));
    }

    public SqliteDatabaseOptions Options { get; }

    public async Task ExecuteAsync(string sql)
    {
        await using SqliteConnection connection = new($"Data Source={Options.DatabasePath}");
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(Options.DatabasePath);
    }
}
