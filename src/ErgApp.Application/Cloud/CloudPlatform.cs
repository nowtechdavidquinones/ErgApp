namespace ErgApp.Application.Cloud;

/// <summary>An account as the platform admin finds it by email: nothing about its boxes.</summary>
public sealed record CloudPlatformAccount(Guid Id, string Email, string DisplayName, bool IsBlocked, bool IsPlatformAdmin, DateTimeOffset? LockedUntil);

/// <summary>A box as the platform admin sees it: who manages it and whether it is suspended, never what happens inside.</summary>
public sealed record CloudPlatformBox(Guid Id, string Name, int MemberCount, IReadOnlyList<string> ManagerEmails, bool IsSuspended);

public sealed record CloudPlatformAdmin(Guid Id, string Email, string DisplayName);

/// <summary>Someone given a box to manage: their temporary password only when their account was just created.</summary>
public sealed record CloudManager(string Email, string? TemporaryPassword);

/// <summary>Where the daily copies go (never with its secret) and how the last copy went.</summary>
/// <param name="Destination">webdav, s3 or sftp.</param>
public sealed record CloudBackupSettings(
    bool Enabled,
    string Destination,
    string? Address,
    string? User,
    bool HasSecret,
    string? Path,
    string? Region,
    int KeepDays,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? LastSuccessAt,
    string? LastMessage,
    long? LastBytes);

/// <summary>What a platform admin sets for the copies; an empty secret keeps the one there was.</summary>
public sealed record CloudBackupDraft(bool Enabled, string Destination, string? Address, string? User, string? Secret, string? Path, string? Region, int KeepDays);

/// <summary>
/// The platform's own actions: security and rescue, each with a reason that goes to the audit. The server allows them
/// only to platform admins and never opens a box's insides to them.
/// </summary>
public interface ICloudPlatform
{
    Task<CloudPlatformAccount> FindAccountAsync(Uri server, string accessToken, string email, CancellationToken cancellationToken);

    Task BlockAsync(Uri server, string accessToken, Guid userId, bool block, string reason, CancellationToken cancellationToken);

    Task RevokeSessionsAsync(Uri server, string accessToken, Guid userId, string reason, CancellationToken cancellationToken);

    Task<string> ResetPasswordAsync(Uri server, string accessToken, Guid userId, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudPlatformBox>> BoxesAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task<CloudManager> CreateBoxAsync(Uri server, string accessToken, string name, string managerEmail, string? managerName, string reason, CancellationToken cancellationToken);

    Task<CloudManager> AssignManagerAsync(Uri server, string accessToken, Guid boxId, string email, string? name, string reason, CancellationToken cancellationToken);

    Task SuspendBoxAsync(Uri server, string accessToken, Guid boxId, bool suspend, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudPlatformAdmin>> AdminsAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task GrantAdminAsync(Uri server, string accessToken, string email, string reason, CancellationToken cancellationToken);

    Task RevokeAdminAsync(Uri server, string accessToken, Guid userId, string reason, CancellationToken cancellationToken);

    Task<CloudBackupSettings> BackupSettingsAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task<CloudBackupSettings> SaveBackupSettingsAsync(Uri server, string accessToken, CloudBackupDraft draft, string reason, CancellationToken cancellationToken);
}

/// <summary>The platform as its admins run it from the app; each action goes straight to the server.</summary>
public sealed class PlatformAdmin(CloudConnection cloud, ICloudPlatform api)
{
    public async Task<bool> IsPlatformAdminAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.Account?.IsPlatformAdmin == true;

    public async Task<Guid?> MeAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.Account?.UserId;

    public Task<CloudReply<T>> RunAsync<T>(Func<ICloudPlatform, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }

    public Task<CloudReply<bool>> RunAsync(Func<ICloudPlatform, Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }
}
