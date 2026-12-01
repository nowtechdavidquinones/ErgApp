using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Accounts;

/// <summary>Email and password open a session on a device. A wrong email and a wrong password look exactly the same.</summary>
public sealed class SignIn(IAccountStore store, IPasswordHasher hasher, SessionStarter sessions, TimeProvider timeProvider)
{
    /// <summary>Checked when the email is unknown, so that answering takes as long as for a real account.</summary>
    private static readonly Lazy<string> s_dummyHash = new(() => "unknown");

    public async Task<Outcome<SignedIn>> ExecuteAsync(string? email, string? password, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        DateTimeOffset now = timeProvider.GetUtcNow();
        UserAccount? user = EmailAddress.TryCreate(email, out EmailAddress? address)
            ? await store.FindUserByEmailAsync(address!, cancellationToken)
            : null;

        if (user is null)
        {
            hasher.Verify(s_dummyHash.Value, password ?? string.Empty);
            store.Add(AuditEntry.Record(now, "sign_in_failed", null, ipAddress: client.IpAddress, device: client.Device, detail: "unknown email"));
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Fail<SignedIn>(AccountError.InvalidCredentials);
        }

        if (user.IsLockedOut(now))
        {
            store.Add(AuditEntry.Record(now, "sign_in_locked", user.Id, ipAddress: client.IpAddress, device: client.Device));
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Fail<SignedIn>(AccountError.LockedOut);
        }

        PasswordCheck check = hasher.Verify(user.PasswordHash, password ?? string.Empty);
        if (check == PasswordCheck.Wrong)
        {
            user.RecordFailedSignIn(now);
            store.Add(AuditEntry.Record(now, "sign_in_failed", user.Id, ipAddress: client.IpAddress, device: client.Device, detail: "wrong password"));
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Fail<SignedIn>(AccountError.InvalidCredentials);
        }

        if (user.IsBlocked)
        {
            store.Add(AuditEntry.Record(now, "sign_in_blocked", user.Id, ipAddress: client.IpAddress, device: client.Device));
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Fail<SignedIn>(AccountError.Blocked);
        }

        if (check == PasswordCheck.RightButOutdated)
        {
            user.UpgradePasswordHash(hasher.Hash(password!));
        }

        user.RecordSignIn();
        SignedIn signedIn = sessions.Start(user, client.Device);
        store.Add(AuditEntry.Record(now, "signed_in", user.Id, ipAddress: client.IpAddress, device: client.Device));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(signedIn);
    }
}
