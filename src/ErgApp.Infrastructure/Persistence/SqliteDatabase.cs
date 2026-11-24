using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Persistence;

public sealed class SqliteDatabase
{
    private readonly string _connectionString;
    private volatile bool _isMigrated;

    public SqliteDatabase(SqliteDatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = options.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();
    }

    internal async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        SqliteConnection connection = new(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            if (!_isMigrated)
            {
                await SqliteSchema.MigrateAsync(connection, cancellationToken);
                _isMigrated = true;
            }

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
