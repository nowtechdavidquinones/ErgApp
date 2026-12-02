using System.Text.Json;

using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Persistence;

/// <summary>The last inbox the server gave each account, kept on the phone for when there is no network.</summary>
public sealed class SqliteNoticeCache(SqliteDatabase database, TimeProvider timeProvider) : INoticeCache
{
    public async Task SaveAsync(Guid userId, CloudNoticePage page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        string document = JsonSerializer.Serialize(CachedNoticePageDocument.From(page), PersistenceJsonContext.Default.CachedNoticePageDocument);
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO cloud_cache (key, saved_at_unix_ms, document) VALUES ($key, $savedAt, $document)
            ON CONFLICT (key) DO UPDATE SET saved_at_unix_ms = excluded.saved_at_unix_ms, document = excluded.document;
            """;
        command.Parameters.AddWithValue("$key", Key(userId));
        command.Parameters.AddWithValue("$savedAt", timeProvider.GetUtcNow().ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$document", document);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<CloudNoticePage?> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM cloud_cache WHERE key = $key;";
        command.Parameters.AddWithValue("$key", Key(userId));
        if (await command.ExecuteScalarAsync(cancellationToken) is not string document)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(document, PersistenceJsonContext.Default.CachedNoticePageDocument)?.ToPage();
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            // What an older version kept and this one cannot read is simply not there.
            return null;
        }
    }

    private static string Key(Guid userId) => $"notices:{userId}";
}
