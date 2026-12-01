using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>Access tokens signed with ES256 carrying only sub, sid and stamp (plus iss, aud, iat and exp); refresh tokens are random and only their SHA-256 is kept.</summary>
internal sealed class JwtTokenService(SigningKeys keys, IOptions<TokenOptions> options, TimeProvider timeProvider) : ITokenService
{
    public const string SessionClaim = "sid";
    public const string StampClaim = "stamp";

    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken IssueAccessToken(UserAccount user, Session session)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(session);
        TokenOptions settings = options.Value;
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        DateTime expires = now + settings.AccessTokenLifetime;
        string token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = keys.Signing,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(SessionClaim, session.Id.ToString()),
                new Claim(StampClaim, user.SecurityStamp),
            ]),
        });
        return new AccessToken(token, new DateTimeOffset(expires, TimeSpan.Zero));
    }

    public RefreshToken NewRefreshToken()
    {
        string value = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        return new RefreshToken(value, HashRefreshToken(value));
    }

    public string HashRefreshToken(string refreshToken)
    {
        ArgumentNullException.ThrowIfNull(refreshToken);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
    }
}
