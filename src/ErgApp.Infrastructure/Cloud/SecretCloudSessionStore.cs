using System.Text.Json;
using System.Text.Json.Serialization;

using ErgApp.Application.Cloud;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>A small secret kept by the platform's secure storage (Android Keystore, iOS Keychain).</summary>
public interface ISecretStore
{
    Task<string?> GetAsync(string key);

    Task SetAsync(string key, string value);

    void Remove(string key);
}

/// <summary>The server session as one JSON secret. Anything unreadable counts as no session, never as an error.</summary>
public sealed class SecretCloudSessionStore(ISecretStore secrets) : ICloudSessionStore
{
    internal const string Key = "thre3ways.cloud.session.v1";

    public async Task<CloudSession?> LoadAsync(CancellationToken cancellationToken)
    {
        string? json;
        try
        {
            json = await secrets.GetAsync(Key);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Secure storage can be lost (backup restored on another phone, keys reset): no session then.
            return null;
        }

        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, CloudSessionJsonContext.Default.CloudSessionDocument)?.ToSession();
        }
        catch (Exception exception) when (exception is JsonException or UriFormatException or ArgumentException)
        {
            secrets.Remove(Key);
            return null;
        }
    }

    public Task SaveAsync(CloudSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        return secrets.SetAsync(Key, JsonSerializer.Serialize(CloudSessionDocument.From(session), CloudSessionJsonContext.Default.CloudSessionDocument));
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        secrets.Remove(Key);
        return Task.CompletedTask;
    }
}

internal sealed record CloudSessionDocument(
    string Server,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    Guid SessionId,
    bool MustChangePassword,
    CloudAccountDocument? Account,
    DateTimeOffset? LinkedAt = null,
    Guid? ActiveBoxId = null)
{
    public static CloudSessionDocument From(CloudSession session) => new(
        session.Server.ToString(),
        session.Tokens.AccessToken,
        session.Tokens.AccessTokenExpiresAt,
        session.Tokens.RefreshToken,
        session.Tokens.SessionId,
        session.Tokens.MustChangePassword,
        session.Account is { } account
            ? new CloudAccountDocument(account.UserId, account.Email, account.DisplayName, [.. account.Boxes.Select(box => new CloudBoxDocument(box.BoxId, box.Name, box.CanManage, box.IsCoach, box.IsSuspended))], account.IsPlatformAdmin)
            : null,
        session.LinkedAt,
        session.ActiveBoxId);

    public CloudSession ToSession() => new(
        new Uri(Server, UriKind.Absolute),
        new CloudTokens(AccessToken, AccessTokenExpiresAt, RefreshToken, SessionId, MustChangePassword),
        Account is { } account
            ? new CloudAccount(account.UserId, account.Email, account.DisplayName, [.. (account.Boxes ?? []).Select(box => new CloudBox(box.BoxId, box.Name, box.CanManage, box.IsCoach, box.IsSuspended))])
            {
                IsPlatformAdmin = account.IsPlatformAdmin,
            }
            : null)
    {
        // A session saved before this field existed: nothing it already holds is shared with the box by surprise.
        LinkedAt = LinkedAt ?? DateTimeOffset.MaxValue,
        ActiveBoxId = ActiveBoxId,
    };
}

internal sealed record CloudAccountDocument(Guid UserId, string Email, string DisplayName, IReadOnlyList<CloudBoxDocument>? Boxes, bool IsPlatformAdmin = false);

internal sealed record CloudBoxDocument(Guid BoxId, string Name, bool CanManage, bool IsCoach, bool IsSuspended);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(CloudSessionDocument))]
internal sealed partial class CloudSessionJsonContext : JsonSerializerContext;
