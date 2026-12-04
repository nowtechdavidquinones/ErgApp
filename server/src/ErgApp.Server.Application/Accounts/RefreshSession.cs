using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Accounts;

/// <summary>A refresh token, used once, gives a new access token and the next refresh token. An old one coming back ends the session.</summary>
public sealed class RefreshSession(IAccountStore store, ITokenService tokens, ISessionCache cache, IOptions<AccountOptions> options, TimeProvider timeProvider)
{
    public async Task<Outcome<SignedIn>> ExecuteAsync(string? refreshToken, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidRefreshToken);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        string presented = tokens.HashRefreshToken(refreshToken);
        Session? session = await store.FindSessionByRefreshHashAsync(presented, cancellationToken);
        if (session is null)
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidRefreshToken);
        }

        UserAccount? user = await store.FindUserAsync(session.UserId, cancellationToken);
        if (user is null || user.IsBlocked)
        {
            session.Revoke(now);
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Fail<SignedIn>(AccountError.InvalidRefreshToken);
        }

        RefreshToken next = tokens.NewRefreshToken();
        switch (session.Refresh(presented, next.Hash, now, options.Value.SessionLifetime))
        {
            case RefreshOutcome.Renewed:
                await store.SaveChangesAsync(cancellationToken);
                AccessToken access = tokens.IssueAccessToken(user, session);
                return Outcome.Success(new SignedIn(access.Value, access.ExpiresAt, next.Value, session.Id, user.MustChangePassword) { UserId = user.Id });

            case RefreshOutcome.ReuseDetected:
                store.Add(AuditEntry.Record(now, "refresh_token_reused", user.Id, ipAddress: client.IpAddress, device: client.Device, detail: $"session {session.Id}"));
                await store.SaveChangesAsync(cancellationToken);
                cache.Forget(user.Id);
                return Outcome.Fail<SignedIn>(AccountError.InvalidRefreshToken);

            default:
                return Outcome.Fail<SignedIn>(AccountError.InvalidRefreshToken);
        }
    }
}
