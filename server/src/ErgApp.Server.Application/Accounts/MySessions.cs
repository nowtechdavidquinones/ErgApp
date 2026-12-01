using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Accounts;

/// <summary>The caller's own sessions: see them, end one, end this one, or end them all. Nobody else's are ever touched.</summary>
public sealed class MySessions(IAccountStore store, IPasswordHasher hasher, ISessionCache cache, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<SessionView>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<Session> sessions = await store.SessionsOfAsync(caller.UserId, cancellationToken);
        return [.. sessions
            .Where(session => session.IsActive(now))
            .OrderByDescending(session => session.LastUsedAt.UtcTicks)
            .Select(session => new SessionView(session.Id, session.DeviceName, session.CreatedAt, session.LastUsedAt, session.Id == caller.SessionId))];
    }

    /// <summary>Ends one of the caller's sessions; another user's session is reported as not found.</summary>
    public async Task<Outcome<bool>> RevokeAsync(Caller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Session? session = await store.FindSessionAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        session.Revoke(now);
        store.Add(AuditEntry.Record(now, "session_revoked", caller.UserId, ipAddress: caller.Client.IpAddress, device: caller.Client.Device, detail: $"session {sessionId}"));
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(caller.UserId);
        return Outcome.Success(true);
    }

    public Task<Outcome<bool>> SignOutAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return RevokeAsync(caller, caller.SessionId, cancellationToken);
    }

    /// <summary>Asks for the password again, changes the security stamp and ends every session: no old token works any more.</summary>
    public async Task<Outcome<bool>> RevokeAllAsync(Caller caller, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (hasher.Verify(user.PasswordHash, password ?? string.Empty) == PasswordCheck.Wrong)
        {
            return Outcome.Fail<bool>(AccountError.InvalidCredentials);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        user.RenewSecurityStamp();
        await RevokeEveryAsync(store, user.Id, now, cancellationToken);
        store.Add(AuditEntry.Record(now, "signed_out_everywhere", user.Id, ipAddress: caller.Client.IpAddress, device: caller.Client.Device));
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        return Outcome.Success(true);
    }

    internal static async Task RevokeEveryAsync(IAccountStore store, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (Session session in await store.SessionsOfAsync(userId, cancellationToken))
        {
            session.Revoke(now);
        }
    }
}
