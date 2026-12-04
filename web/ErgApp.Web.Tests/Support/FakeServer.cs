using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ErgApp.Web.Tests.Support;

/// <summary>
/// The API as the panel sees it, in memory: each route answers what a test says (a contract serialized as the server
/// would, or a problem with its code), and every request is kept to check what the panel sent.
/// </summary>
internal sealed class FakeServer : HttpMessageHandler
{
    public static readonly Uri Address = new("https://api.splitbox.test/");

    private readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes = new(StringComparer.Ordinal);

    public List<(HttpMethod Method, string Path, string? Token, bool PanelHeader, string Body)> Requests { get; } = [];

    /// <summary>The answer to a method and path (the query included, when the panel sends one).</summary>
    public FakeServer On(HttpMethod method, string path, Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        _routes[$"{method} {path}"] = answer;
        return this;
    }

    public FakeServer On<T>(HttpMethod method, string path, T value, JsonTypeInfo<T> type)
        => On(method, path, _ => Json(value, type));

    public FakeServer Empty(HttpMethod method, string path) => On(method, path, _ => new HttpResponseMessage(HttpStatusCode.NoContent));

    public FakeServer Problem(HttpMethod method, string path, HttpStatusCode status, string code, params string[] details)
        => On(method, path, _ => ProblemOf(status, code, details));

    public static HttpResponseMessage Json<T>(T value, JsonTypeInfo<T> type)
        => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value, type), Encoding.UTF8, "application/json") };

    public static HttpResponseMessage ProblemOf(HttpStatusCode status, string code, params string[] details)
        => new(status) { Content = new StringContent(JsonSerializer.Serialize(new { title = "refused", code, details }), Encoding.UTF8, "application/problem+json") };

    public int Count(HttpMethod method, string path) => Requests.Count(request => request.Method == method && request.Path == path);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.IsAbsoluteUri ? request.RequestUri.PathAndQuery.TrimStart('/') : request.RequestUri.OriginalString;
        string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method, path, request.Headers.Authorization?.Parameter, request.Headers.Contains("X-Splitbox-Web"), body));
        return _routes.TryGetValue($"{request.Method} {path}", out Func<HttpRequestMessage, HttpResponseMessage>? answer)
            ? answer(request)
            : ProblemOf(HttpStatusCode.NotFound, "not_found");
    }
}
