using System.Net;
using System.Text;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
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
        "POST /v1/auth/sign-in",
        "POST /v1/auth/refresh",
        "POST /v1/auth/register",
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
        using ServerFactory server = new();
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
        using ServerFactory server = new();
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

    private static List<ApiEndpoint> Endpoints(ServerFactory server)
    {
        EndpointDataSource source = server.Services.GetRequiredService<EndpointDataSource>();
        return [.. source.Endpoints.OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"]).Select(method => new ApiEndpoint(
                method,
                endpoint.RoutePattern.RawText ?? string.Empty,
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)))];
    }

    private sealed record ApiEndpoint(string Method, string Pattern, bool IsAnonymous)
    {
        public string Name => $"{Method} {Normalized}";

        private string Normalized
        {
            get
            {
                string path = Pattern.StartsWith('/') ? Pattern : "/" + Pattern;
                return path.Length > 1 ? path.TrimEnd('/') : path;
            }
        }

        public HttpRequestMessage Request()
        {
            HttpRequestMessage request = new(new HttpMethod(Method), Path(Guid.NewGuid().ToString()));
            if (Method is "POST" or "PUT")
            {
                request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            }

            return request;
        }

        private string Path(string id)
        {
            return System.Text.RegularExpressions.Regex.Replace(Normalized, "{[^}]+}", id);
        }
    }
}
