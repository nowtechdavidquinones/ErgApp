using System.IdentityModel.Tokens.Jwt;

using ErgApp.Server.Infrastructure.Security;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ErgApp.Server.Api.Security;

/// <summary>
/// Nobody gets in without a valid access token: signed by one of our keys, for this audience, not expired, and still
/// belonging to a live session whose user has the stamp the token carries. Anonymous endpoints are marked one by one.
/// </summary>
internal static class AuthenticationSetup
{
    public static IServiceCollection AddServerAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SigningKeys, IOptions<TokenOptions>, TimeProvider>((bearer, keys, tokens, timeProvider) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TimeProvider = timeProvider;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = tokens.Value.Issuer,
                    ValidAudience = tokens.Value.Audience,
                    IssuerSigningKeys = keys.ValidationKeys,
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    LifetimeValidator = (notBefore, expires, _, parameters) => IsWithinLifetime(notBefore, expires, parameters.ClockSkew, timeProvider),
                };
                bearer.Events = new JwtBearerEvents { OnTokenValidated = CheckSessionAsync };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    /// <summary>The token's own dates against the server's clock (the one tests can move), with the allowed skew.</summary>
    private static bool IsWithinLifetime(DateTime? notBefore, DateTime? expires, TimeSpan skew, TimeProvider timeProvider)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        return expires is DateTime end && end.ToUniversalTime() > now - skew
            && (notBefore is not DateTime start || start.ToUniversalTime() <= now + skew);
    }

    private static async Task CheckSessionAsync(TokenValidatedContext context)
    {
        if (!CallerClaims.TryRead(context.Principal, out Guid userId, out Guid sessionId, out string stamp))
        {
            context.Fail("The token does not say who it belongs to.");
            return;
        }

        SessionValidator validator = context.HttpContext.RequestServices.GetRequiredService<SessionValidator>();
        if (!await validator.IsValidAsync(userId, sessionId, stamp, context.HttpContext.RequestAborted))
        {
            context.Fail("The session has ended.");
        }
    }
}
