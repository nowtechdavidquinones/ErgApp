using System.Text;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Api;

/// <summary>Every endpoint the server has, read from its routing, so a new endpoint is checked without anyone remembering to.</summary>
internal static partial class ApiEndpoints
{
    public static List<ApiEndpoint> Of(ServerFactory server)
    {
        EndpointDataSource source = server.Services.GetRequiredService<EndpointDataSource>();
        return [.. source.Endpoints.OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"]).Select(method => new ApiEndpoint(
                method,
                endpoint.RoutePattern.RawText ?? string.Empty,
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)))];
    }

    [GeneratedRegex("{(?<name>[^}:]+)[^}]*}")]
    internal static partial Regex Parameter();
}

internal sealed record ApiEndpoint(string Method, string Pattern, bool IsAnonymous)
{
    public string Name => $"{Method} {Path}";

    /// <summary>The route as written, with a leading and no trailing slash, e.g. <c>/v1/boxes/{boxId:guid}/members</c>.</summary>
    public string Path
    {
        get
        {
            string path = Pattern.StartsWith('/') ? Pattern : "/" + Pattern;
            return path.Length > 1 ? path.TrimEnd('/') : path;
        }
    }

    public bool IsChange => Method is not "GET";

    /// <summary>A request with every route parameter filled in (a new id when none is given) and an empty JSON body.</summary>
    public HttpRequestMessage Request(IReadOnlyDictionary<string, string>? values = null, string? accessToken = null)
    {
        string url = ApiEndpoints.Parameter().Replace(Path, match =>
            values is not null && values.TryGetValue(match.Groups["name"].Value, out string? value) ? value : Guid.NewGuid().ToString());
        HttpRequestMessage request = new(new HttpMethod(Method), url);
        if (Method is "POST" or "PUT")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        if (accessToken is not null)
        {
            request.Headers.Authorization = new("Bearer", accessToken);
        }

        return request;
    }
}
