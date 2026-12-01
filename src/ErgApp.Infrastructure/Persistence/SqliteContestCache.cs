using System.Text.Json;

using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Persistence.Documents;

using Microsoft.Data.Sqlite;

namespace ErgApp.Infrastructure.Persistence;

/// <summary>The last contests between friends the server gave each account, kept on the phone for when there is no network.</summary>
public sealed class SqliteContestCache(SqliteDatabase database, TimeProvider timeProvider) : IContestCache
{
    public async Task SaveAsync(Guid userId, IReadOnlyList<CloudContest> contests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contests);
        string document = JsonSerializer.Serialize<IReadOnlyList<CachedContestDocument>>([.. contests.Select(CachedContestDocument.From)], PersistenceJsonContext.Default.IReadOnlyListCachedContestDocument);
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

    public async Task<IReadOnlyList<CloudContest>> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await database.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM cloud_cache WHERE key = $key;";
        command.Parameters.AddWithValue("$key", Key(userId));
        if (await command.ExecuteScalarAsync(cancellationToken) is not string document)
        {
            return [];
        }

        try
        {
            IReadOnlyList<CachedContestDocument>? kept = JsonSerializer.Deserialize(document, PersistenceJsonContext.Default.IReadOnlyListCachedContestDocument);
            return [.. (kept ?? []).Select(contest => contest.ToContest())];
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            // What an older version kept and this one cannot read is simply not there.
            return [];
        }
    }

    private static string Key(Guid userId) => $"contests:{userId}";
}
