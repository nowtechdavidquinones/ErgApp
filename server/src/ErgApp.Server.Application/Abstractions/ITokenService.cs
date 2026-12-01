using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Abstractions;

public interface ITokenService
{
    /// <summary>A short access token that says only who the user is, which session it belongs to and the security stamp it was issued with.</summary>
    AccessToken IssueAccessToken(UserAccount user, Session session);

    /// <summary>A new random refresh token; only its hash is kept.</summary>
    RefreshToken NewRefreshToken();

    string HashRefreshToken(string refreshToken);
}

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

public sealed record RefreshToken(string Value, string Hash);
