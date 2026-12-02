using System.Net.Http.Json;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Platform;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The platform admin's actions.</summary>
public sealed partial class HttpCloudApi : ICloudPlatform
{
    public Task<CloudPlatformAccount> FindAccountAsync(Uri server, string accessToken, string email, CancellationToken cancellationToken)
        => SendAsync<object, PlatformAccountResponse, CloudPlatformAccount>(
            server, HttpMethod.Get, $"v1/platform/accounts?email={Uri.EscapeDataString(email)}", accessToken, null, null, ContractsJsonContext.Default.PlatformAccountResponse,
            account => new CloudPlatformAccount(account.Id, account.Email, account.DisplayName, account.IsBlocked, account.IsPlatformAdmin, account.LockedUntil), cancellationToken);

    public Task BlockAsync(Uri server, string accessToken, Guid userId, bool block, string reason, CancellationToken cancellationToken)
        => PlatformActionAsync(server, accessToken, $"v1/platform/accounts/{userId}/{(block ? "block" : "unblock")}", reason, cancellationToken);

    public Task RevokeSessionsAsync(Uri server, string accessToken, Guid userId, string reason, CancellationToken cancellationToken)
        => PlatformActionAsync(server, accessToken, $"v1/platform/accounts/{userId}/revoke-sessions", reason, cancellationToken);

    public Task<string> ResetPasswordAsync(Uri server, string accessToken, Guid userId, string reason, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/platform/accounts/{userId}/reset-password", accessToken, new PlatformActionRequest(reason),
            ContractsJsonContext.Default.PlatformActionRequest, ContractsJsonContext.Default.TemporaryPasswordResponse, reset => reset.TemporaryPassword, cancellationToken);

    public async Task<IReadOnlyList<CloudPlatformBox>> BoxesAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<PlatformBoxResponse>, IReadOnlyList<CloudPlatformBox>>(
            server, HttpMethod.Get, "v1/platform/boxes", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListPlatformBoxResponse,
            boxes => [.. boxes.Select(box => new CloudPlatformBox(box.Id, box.Name, box.MemberCount, box.ManagerEmails, box.IsSuspended))], cancellationToken);

    public Task<CloudManager> CreateBoxAsync(Uri server, string accessToken, string name, string managerEmail, string? managerName, string reason, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, "v1/platform/boxes", accessToken, new CreatePlatformBoxRequest(name, managerEmail, managerName, reason),
            ContractsJsonContext.Default.CreatePlatformBoxRequest, ContractsJsonContext.Default.CreatedPlatformBoxResponse,
            created => new CloudManager(created.ManagerEmail, created.TemporaryPassword), cancellationToken);

    public Task<CloudManager> AssignManagerAsync(Uri server, string accessToken, Guid boxId, string email, string? name, string reason, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/platform/boxes/{boxId}/managers", accessToken, new AssignManagerRequest(email, name, reason),
            ContractsJsonContext.Default.AssignManagerRequest, ContractsJsonContext.Default.AssignedManagerResponse,
            assigned => new CloudManager(assigned.Email, assigned.TemporaryPassword), cancellationToken);

    public Task SuspendBoxAsync(Uri server, string accessToken, Guid boxId, bool suspend, string reason, CancellationToken cancellationToken)
        => PlatformActionAsync(server, accessToken, $"v1/platform/boxes/{boxId}/{(suspend ? "suspend" : "reactivate")}", reason, cancellationToken);

    public async Task<IReadOnlyList<CloudPlatformAdmin>> AdminsAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<PlatformAdminResponse>, IReadOnlyList<CloudPlatformAdmin>>(
            server, HttpMethod.Get, "v1/platform/admins", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListPlatformAdminResponse,
            admins => [.. admins.Select(admin => new CloudPlatformAdmin(admin.Id, admin.Email, admin.DisplayName))], cancellationToken);

    public Task GrantAdminAsync(Uri server, string accessToken, string email, string reason, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, "v1/platform/admins", accessToken, JsonContent.Create(new GrantPlatformAdminRequest(email, reason), ContractsJsonContext.Default.GrantPlatformAdminRequest), cancellationToken);

    public Task RevokeAdminAsync(Uri server, string accessToken, Guid userId, string reason, CancellationToken cancellationToken)
        => PlatformActionAsync(server, accessToken, $"v1/platform/admins/{userId}/revoke", reason, cancellationToken);

    private Task PlatformActionAsync(Uri server, string accessToken, string path, string reason, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, path, accessToken, JsonContent.Create(new PlatformActionRequest(reason), ContractsJsonContext.Default.PlatformActionRequest), cancellationToken);

    public Task<CloudBackupSettings> BackupSettingsAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendAsync<object, BackupSettingsResponse, CloudBackupSettings>(
            server, HttpMethod.Get, "v1/platform/backup", accessToken, null, null, ContractsJsonContext.Default.BackupSettingsResponse, ToBackup, cancellationToken);

    public Task<CloudBackupSettings> SaveBackupSettingsAsync(Uri server, string accessToken, CloudBackupDraft draft, string reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return SendAsync(
            server, HttpMethod.Put, "v1/platform/backup", accessToken,
            new BackupSettingsRequest(draft.Enabled, draft.Destination, draft.Address, draft.User, draft.Secret, draft.Path, draft.Region, draft.KeepDays, reason),
            ContractsJsonContext.Default.BackupSettingsRequest, ContractsJsonContext.Default.BackupSettingsResponse, ToBackup, cancellationToken);
    }

    private static CloudBackupSettings ToBackup(BackupSettingsResponse settings) => new(
        settings.Enabled, settings.Destination, settings.Address, settings.User, settings.HasSecret, settings.Path, settings.Region, settings.KeepDays,
        settings.LastAttemptAt, settings.LastSuccessAt, settings.LastMessage, settings.LastBytes);
}
