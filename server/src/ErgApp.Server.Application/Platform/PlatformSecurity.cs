using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Platform;

/// <summary>
/// What the platform admin can do with an account: find it by its email, block or unblock it, end all its sessions
/// and give it a temporary password, always with a reason that goes to the audit. Never on themselves or another
/// platform admin. Nothing about any box's data: they are not a back door into the boxes.
/// </summary>
public sealed class PlatformSecurity(
    IAccountStore store,
    PlatformAccess access,
    IPasswordHasher hasher,
    ITemporaryPasswords temporaryPasswords,
    ISessionCache cache,
    TimeProvider timeProvider)
{
    public async Task<Outcome<PlatformAccountView>> FindAsync(Caller caller, string? email, CancellationToken cancellationToken)
    {
        Outcome<UserAccount> admin = await access.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<PlatformAccountView>(admin.Error!.Value);
        }

        UserAccount? user = EmailAddress.TryCreate(email, out EmailAddress? address) ? await store.FindUserByEmailAsync(address!, cancellationToken) : null;
        return user is null
            ? Outcome.Fail<PlatformAccountView>(AccountError.NotFound)
            : Outcome.Success(new PlatformAccountView(user.Id, user.Email.Value, user.DisplayName, user.IsBlocked, user.IsPlatformAdmin, user.LockedUntil, user.CreatedAt));
    }

    /// <summary>A temporary password for someone who lost theirs; every session of the account ends.</summary>
    public async Task<Outcome<string>> ResetPasswordAsync(Caller caller, Guid userId, string? reason, CancellationToken cancellationToken)
    {
        string temporary = temporaryPasswords.Generate();
        Outcome<bool> outcome = await ActAsync(caller, userId, reason, "password_reset_by_platform", (user, now) =>
        {
            user.ResetPassword(hasher.Hash(temporary));
            return true;
        }, cancellationToken);
        return outcome.Succeeded ? Outcome.Success(temporary) : Outcome.Fail<string>(outcome.Error!.Value);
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
        Outcome<UserAccount> admin = await access.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<bool>(admin.Error!.Value);
        }

        string? why = PlatformAccess.Reason(reason);
        if (why is null)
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
}

public sealed record PlatformAccountView(Guid Id, string Email, string DisplayName, bool IsBlocked, bool IsPlatformAdmin, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);
