using System.Net;
using System.Text;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ErgApp.Server.Tests.Api;

/// <summary>Walks every endpoint the server has, so a new one cannot be left open by mistake.</summary>
public sealed class AuthorizationMatrixTests
{
    /// <summary>The only endpoints anybody may call without signing in. Adding one here is a decision, not an accident.</summary>
    private static readonly string[] s_anonymous =
    [
        "GET /health/live",
        "GET /health/ready",
        // The copies' container: no user token, but only on the stack's internal port and with the stack's token (404 otherwise).
        "GET /internal/backup",
        "POST /internal/backup/report",
        "POST /v1/auth/forgot-password",
        // A new account with a box's code: useless without a valid open code, and the account waits for a manager.
        "POST /v1/auth/join",
        "POST /v1/auth/reset-password",
        "POST /v1/auth/sign-in",
        "POST /v1/auth/refresh",
        "POST /v1/auth/register",
        // The Concept2 Logbook sends the athlete back here: it works only with the one-time state of a connection under way.
        "GET /v1/concept2/callback",
        // A shared workout's link page: only its title while the link lets people in (few tries per address).
        "GET /s/{invite}",
        // The web panel's sign-in and renewal: its own header, its origin only, few tries per address.
        "POST /v1/web/sign-in",
        "POST /v1/web/refresh",
        // The box screen's page, its own script and style and the poses of its pictograms: no data in them.
        "GET /tv",
        "GET /tv/moves.js",
        "GET /tv/moves.json",
        "GET /tv/tv.css",
        "GET /tv/tv.js",
        // A box screen: a new code (few per address), then only the one session a coach paired it with, by its token.
        "GET /v1/tv",
        "POST /v1/tv",
    ];

    [Fact]
    public void OnlyTheListedEndpoints_AreOpenWithoutSigningIn()
    {
        using ServerFactory server = new();
        using HttpClient _ = server.CreateClient();

        string[] open = [.. Endpoints(server).Where(endpoint => endpoint.IsAnonymous).Select(endpoint => endpoint.Name).Order(StringComparer.Ordinal)];

        Assert.Equal(s_anonymous.Order(StringComparer.Ordinal), open);
    }

    [Fact]
    public async Task EveryOtherEndpoint_WithoutAToken_IsUnauthorized()
    {
        // Every endpoint from one address in a few seconds: more than the general limit allows, which is not what is tested here.
        using ServerFactory server = new(new() { ["RequestLimits:PermitsPerMinute"] = "10000" });
        using HttpClient client = server.CreateClient();

        foreach (ApiEndpoint endpoint in Endpoints(server).Where(endpoint => !endpoint.IsAnonymous))
        {
            HttpResponseMessage response = await client.SendAsync(endpoint.Request());
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{endpoint.Name} answered {response.StatusCode} without a token.");
        }
    }

    [Fact]
    public async Task EveryOtherEndpoint_WithATokenSignedByAnotherKey_IsUnauthorized()
    {
        // Every endpoint from one address in a few seconds: more than the general limit allows, which is not what is tested here.
        using ServerFactory server = new(new() { ["RequestLimits:PermitsPerMinute"] = "10000" });
        using HttpClient client = server.CreateClient();
        (_, Contracts.V1.Accounts.TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        string forged = Forge(admin.AccessToken);

        foreach (ApiEndpoint endpoint in Endpoints(server).Where(endpoint => !endpoint.IsAnonymous))
        {
            using HttpRequestMessage request = endpoint.Request();
            request.Headers.Authorization = new("Bearer", forged);
            HttpResponseMessage response = await client.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{endpoint.Name} answered {response.StatusCode} to a forged token.");
        }
    }

    [Fact]
    public async Task AnAlteredToken_IsUnauthorized()
    {
        using ServerFactory server = new();
        using HttpClient client = server.CreateClient();
        (_, Contracts.V1.Accounts.TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        string[] parts = admin.AccessToken.Split('.');
        string payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1])).Replace(admin.SessionId.ToString(), Guid.NewGuid().ToString(), StringComparison.Ordinal);
        string altered = $"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}";

        HttpResponseMessage response = await client.WithToken(altered).GetAsync(new Uri("/v1/me", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string Forge(string genuine)
    {
        JsonWebToken token = new(genuine);
        using System.Security.Cryptography.ECDsa other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = token.Issuer,
            Audience = token.Audiences.Single(),
            Expires = token.ValidTo,
            Claims = token.Claims.Where(claim => claim.Type is "sub" or "sid" or "stamp").ToDictionary(claim => claim.Type, claim => (object)claim.Value),
            SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(other) { KeyId = "test-key" }, SecurityAlgorithms.EcdsaSha256),
        });
    }

    private static List<ApiEndpoint> Endpoints(ServerFactory server) => ApiEndpoints.Of(server);
}
