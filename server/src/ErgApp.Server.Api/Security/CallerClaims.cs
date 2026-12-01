using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

using ErgApp.Server.Application.Accounts;

namespace ErgApp.Server.Api.Security;

/// <summary>Who is calling, read from the access token only; ids in the request never stand for the caller.</summary>
internal static class CallerClaims
{
    public const string DeviceHeader = "X-Device";

    public static bool TryRead(ClaimsPrincipal? principal, out Guid userId, out Guid sessionId, out string stamp)
    {
        userId = sessionId = Guid.Empty;
        stamp = principal?.FindFirst("stamp")?.Value ?? string.Empty;
        return Guid.TryParse(principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out userId)
            && Guid.TryParse(principal?.FindFirst("sid")?.Value, out sessionId)
            && stamp.Length > 0;
    }

    public static Caller Caller(this HttpContext context)
    {
        return TryRead(context.User, out Guid userId, out Guid sessionId, out _)
            ? new Caller(userId, sessionId, context.Client())
            : throw new InvalidOperationException("An endpoint that needs a signed-in user was reached without one.");
    }

    public static ClientInfo Client(this HttpContext context, string? device = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        string? fromHeader = context.Request.Headers[DeviceHeader].FirstOrDefault();
        return new ClientInfo(context.Connection.RemoteIpAddress?.ToString(), device ?? fromHeader, Language(context));
    }

    /// <summary>The language the app asks for (Accept-Language), only to write messages in it.</summary>
    private static string? Language(HttpContext context)
    {
        string? language = context.Request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(value => value.Quality ?? 1)
            .Select(value => value.Value.Value)
            .FirstOrDefault(value => value is not null && value != "*");
        return language is { Length: <= 16 } ? language : null;
    }
}
