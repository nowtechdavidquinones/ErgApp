using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Platform;

/// <summary>
/// What the platform admin can do: find an account by its email, block or unblock it and end all its sessions, always
/// with a reason that goes to the audit. Nothing about any box: they are not a back door into the boxes' data.
/// </summary>
public sealed class PlatformSecurity(IAccountStore store, ISessionCache cache, TimeProvider timeProvider)
{
    public const int MaximumReasonLength = AuditEntry.MaximumDetailLength - 40;

    public async Task<Outcome<PlatformAccountView>> FindAsync(Caller caller, string? email, CancellationToken cancellationToken)
    {
        if (!await IsPlatformAdminAsync(caller, cancellationToken))
        {
            return Outcome.Fail<PlatformAccountView>(AccountError.NotFound);
        }

        UserAccount? user = EmailAddress.TryCreate(email, out EmailAddress? address) ? await store.FindUserByEmailAsync(address!, cancellationToken) : null;
        return user is null
            ? Outcome.Fail<PlatformAccountView>(AccountError.NotFound)
            : Outcome.Success(new PlatformAccountView(user.Id, user.Email.Value, user.DisplayName, user.IsBlocked, user.LockedUntil, user.CreatedAt));
    }

    public Task<Outcome<bool>> BlockAsync(Caller caller, Guid userId, string? reason, CancellationToken cancellationToken)
        => ActAsync(caller, userId, reason, "account_blocked", (user, now) =>
        {
            user.Block();
            return true;
        }, cancellationToken);

    public Task<Outcome<bool>> UnblockAsync(Caller caller, Guid userId, string? reason, CancellationToken cancellationToken)
        => ActAsync(caller, userId, reason, "account_unblocked", (user, now) =>
        {
            user.Unblock();
            user.RecordSignIn();
            return false;
        }, cancellationToken);

    public Task<Outcome<bool>> RevokeSessionsAsync(Caller caller, Guid userId, string? reason, CancellationToken cancellationToken)
        => ActAsync(caller, userId, reason, "sessions_revoked_by_platform", (user, now) =>
        {
            user.RenewSecurityStamp();
            return true;
        }, cancellationToken);

    /// <summary>The action changes the account; when it returns true every session of the account also ends.</summary>
    private async Task<Outcome<bool>> ActAsync(
        Caller caller,
        Guid userId,
        string? reason,
        string action,
        Func<UserAccount, DateTimeOffset, bool> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!await IsPlatformAdminAsync(caller, cancellationToken))
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        string why = (reason ?? string.Empty).Trim();
        if (why.Length is < 3 or > MaximumReasonLength)
        {
            return Outcome.Fail<bool>(AccountError.ReasonRequired);
        }

        UserAccount? user = await store.FindUserAsync(userId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (user.Id == caller.UserId || user.IsPlatformAdmin)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (change(user, now))
        {
            await MySessions.RevokeEveryAsync(store, user.Id, now, cancellationToken);
        }

        store.Add(AuditEntry.Record(now, action, caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, $"user {user.Id}: {why}"));
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        return Outcome.Success(true);
    }

    private async Task<bool> IsPlatformAdminAsync(Caller caller, CancellationToken cancellationToken)
    {
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        return user is { IsPlatformAdmin: true, MustChangePassword: false, IsBlocked: false };
    }
}

public sealed record PlatformAccountView(Guid Id, string Email, string DisplayName, bool IsBlocked, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);
