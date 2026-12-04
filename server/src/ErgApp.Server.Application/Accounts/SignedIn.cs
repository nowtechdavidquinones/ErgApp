namespace ErgApp.Server.Application.Accounts;

/// <summary>The tokens a device keeps after signing in or renewing its session.</summary>
public sealed record SignedIn(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, Guid SessionId, bool MustChangePassword)
{
    /// <summary>Whose session it is; the web panel checks they coach or manage a box before letting them in.</summary>
    public Guid UserId { get; init; }
}
