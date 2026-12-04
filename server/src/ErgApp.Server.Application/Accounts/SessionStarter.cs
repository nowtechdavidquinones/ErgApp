using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Accounts;

/// <summary>Opens a session for a device and hands out its first tokens.</summary>
public sealed class SessionStarter(IAccountStore store, ITokenService tokens, IOptions<AccountOptions> options, TimeProvider timeProvider)
{
    public SignedIn Start(UserAccount user, string? device)
    {
        ArgumentNullException.ThrowIfNull(user);
        RefreshToken refresh = tokens.NewRefreshToken();
        Session session = Session.Start(user.Id, device, refresh.Hash, timeProvider.GetUtcNow(), options.Value.SessionLifetime);
        store.Add(session);
        AccessToken access = tokens.IssueAccessToken(user, session);
        return new SignedIn(access.Value, access.ExpiresAt, refresh.Value, session.Id, user.MustChangePassword) { UserId = user.Id };
    }
}
