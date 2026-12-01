using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// A new password ends every session, this one included; this device gets a fresh session so it stays signed in. The
/// person is told by email, unless they were replacing a temporary password.
/// </summary>
public sealed class ChangePassword(
    IAccountStore store,
    IPasswordHasher hasher,
    PasswordPolicy policy,
    SessionStarter sessions,
    ISessionCache cache,
    Notifier notifier,
    TimeProvider timeProvider)
{
    public async Task<Outcome<SignedIn>> ExecuteAsync(Caller caller, string? currentPassword, string? newPassword, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<SignedIn>(AccountError.NotFound);
        }

        if (hasher.Verify(user.PasswordHash, currentPassword ?? string.Empty) == PasswordCheck.Wrong)
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidCredentials);
        }

        IReadOnlyList<string> problems = await policy.ProblemsAsync(newPassword, cancellationToken);
        if (problems.Count > 0)
        {
            return Outcome.Fail<SignedIn>(AccountError.WeakPassword, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        bool replacesTemporary = user.MustChangePassword;
        user.ChangePassword(hasher.Hash(newPassword!));
        await MySessions.RevokeEveryAsync(store, user.Id, now, cancellationToken);
        SignedIn signedIn = sessions.Start(user, caller.Client.Device);
        store.Add(AuditEntry.Record(now, "password_changed", user.Id, ipAddress: caller.Client.IpAddress, device: caller.Client.Device));

        // Replacing a temporary password is the expected first step, not news; any other change is told by email.
        if (!replacesTemporary)
        {
            notifier.Queue(user, NotificationKinds.PasswordChanged, caller.Client.Language, new Dictionary<string, string> { ["name"] = user.DisplayName });
        }

        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        notifier.Wake();
        return Outcome.Success(signedIn);
    }
}
