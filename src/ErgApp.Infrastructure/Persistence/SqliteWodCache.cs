using System.Text.Json;

using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Persistence;

/// <summary>The last WODs the server gave for each box, kept on the phone for when there is no network.</summary>
public sealed class SqliteWodCache(SqliteDatabase database, TimeProvider timeProvider) : IWodCache
{
    public async Task SaveAsync(Guid boxId, IReadOnlyList<CloudWod> wods, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wods);
        string document = JsonSerializer.Serialize<IReadOnlyList<CachedWodDocument>>([.. wods.Select(CachedWodDocument.From)], PersistenceJsonContext.Default.IReadOnlyListCachedWodDocument);
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO cloud_cache (key, saved_at_unix_ms, document) VALUES ($key, $savedAt, $document)
            ON CONFLICT (key) DO UPDATE SET saved_at_unix_ms = excluded.saved_at_unix_ms, document = excluded.document;
            """;
        command.Parameters.AddWithValue("$key", Key(boxId));
        command.Parameters.AddWithValue("$savedAt", timeProvider.GetUtcNow().ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$document", document);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CloudWod>> LoadAsync(Guid boxId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM cloud_cache WHERE key = $key;";
        command.Parameters.AddWithValue("$key", Key(boxId));
        if (await command.ExecuteScalarAsync(cancellationToken) is not string document)
        {
            return [];
        }

        try
        {
            IReadOnlyList<CachedWodDocument>? kept = JsonSerializer.Deserialize(document, PersistenceJsonContext.Default.IReadOnlyListCachedWodDocument);
            return [.. (kept ?? []).Select(wod => wod.ToWod())];
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            // What an older version kept and this one cannot read is simply not there.
            return [];
        }
    }

    private static string Key(Guid boxId) => $"wods-open:{boxId}";
}
