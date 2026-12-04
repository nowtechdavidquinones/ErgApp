using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;

using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace ErgApp.Web.Services;

/// <summary>
/// The panel's only way to the server: the same API as the app, with the same permissions. Every request carries the
/// panel's header; the short token goes in Authorization and is renewed from the HttpOnly cookie when it runs out
/// (once per request), so the page never sees the long session.
/// </summary>
public sealed class Api(HttpClient http, Session session) : IDisposable
{
    private const string PanelHeader = "X-Splitbox-Web";

    /// <summary>Where the box's screen opens its pairing code.</summary>
    public string ScreenAddress => new Uri(http.BaseAddress!, "tv").ToString();
    private readonly SemaphoreSlim _renewing = new(1, 1);

    public async Task<bool> SignInAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        WebSessionResponse started = await SendCoreAsync(HttpMethod.Post, "v1/web/sign-in", new WebSignInRequest(email, password),
            ContractsJsonContext.Default.WebSignInRequest, ContractsJsonContext.Default.WebSessionResponse, withCookie: true, authorized: false, cancellationToken) ?? throw new ApiException(500, null, []);
        session.Start(started);
        await LoadAccountAsync(cancellationToken);
        return true;
    }

    /// <summary>On opening the panel: the cookie, if there is one still valid, signs in again without asking.</summary>
    public async Task<bool> ResumeAsync(CancellationToken cancellationToken = default)
    {
        if (!await RenewAsync(cancellationToken))
        {
            return false;
        }

        await LoadAccountAsync(cancellationToken);
        return true;
    }

    public async Task ChangePasswordAsync(string current, string next, CancellationToken cancellationToken = default)
    {
        WebSessionResponse changed = await SendCoreAsync(HttpMethod.Put, "v1/web/password", new ChangePasswordRequest(current, next),
            ContractsJsonContext.Default.ChangePasswordRequest, ContractsJsonContext.Default.WebSessionResponse, withCookie: true, authorized: true, cancellationToken) ?? throw new ApiException(500, null, []);
        session.Start(changed);
        await LoadAccountAsync(cancellationToken);
    }

    public async Task SignOutAsync()
    {
        try
        {
            await SendCoreAsync<object, object>(HttpMethod.Post, "v1/web/sign-out", null, null, null, withCookie: true, authorized: true, CancellationToken.None);
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // Leaving locally is what matters; the server session ends with its own expiry.
        }

        session.End();
    }

    public async Task LoadAccountAsync(CancellationToken cancellationToken = default)
        => session.Know(await GetAsync("v1/me", ContractsJsonContext.Default.AccountResponse, cancellationToken) ?? throw new ApiException(500, null, []));

    public Task<T?> GetAsync<T>(string path, JsonTypeInfo<T> response, CancellationToken cancellationToken = default)
        => SendAsync<object, T>(HttpMethod.Get, path, default, null, response, cancellationToken);

    public Task<TResponse?> SendAsync<TRequest, TResponse>(HttpMethod method, string path, TRequest? body, JsonTypeInfo<TRequest>? request, JsonTypeInfo<TResponse>? response, CancellationToken cancellationToken = default)
        => SendCoreAsync(method, path, body, request, response, withCookie: false, authorized: true, cancellationToken);

    /// <summary>Asks the API without a body back (204).</summary>
    public Task SendAsync(HttpMethod method, string path, CancellationToken cancellationToken = default)
        => SendCoreAsync<object, object>(method, path, null, null, null, withCookie: false, authorized: true, cancellationToken);

    public Task SendAsync<TRequest>(HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> request, CancellationToken cancellationToken = default)
        => SendCoreAsync<TRequest, object>(method, path, body, request, null, withCookie: false, authorized: true, cancellationToken);

    /// <summary>Raw bytes of something the API keeps (a result's photo), for an image shown from memory.</summary>
    public async Task<byte[]> GetBytesAsync(string path, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage answer = await SendWithRenewalAsync(() => Request(HttpMethod.Get, path, null, withCookie: false, authorized: true), authorized: true, cancellationToken);
        await ThrowIfFailedAsync(answer, cancellationToken);
        return await answer.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private async Task<TResponse?> SendCoreAsync<TRequest, TResponse>(HttpMethod method, string path, TRequest? body, JsonTypeInfo<TRequest>? request, JsonTypeInfo<TResponse>? response, bool withCookie, bool authorized, CancellationToken cancellationToken)
    {
        HttpContent? Content() => body is null || request is null ? null : JsonContent.Create(body, request);
        using HttpResponseMessage answer = await SendWithRenewalAsync(() => Request(method, path, Content(), withCookie, authorized), authorized, cancellationToken);
        await ThrowIfFailedAsync(answer, cancellationToken);
        if (response is null || answer.StatusCode == HttpStatusCode.NoContent)
        {
            return default;
        }

        return await answer.Content.ReadFromJsonAsync(response, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendWithRenewalAsync(Func<HttpRequestMessage> make, bool authorized, CancellationToken cancellationToken)
    {
        if (authorized && session.IsSignedIn && session.AccessTokenExpiresAt - DateTimeOffset.UtcNow < TimeSpan.FromSeconds(30))
        {
            await RenewAsync(cancellationToken);
        }

        using HttpRequestMessage first = make();
        HttpResponseMessage answer = await http.SendAsync(first, cancellationToken);
        if (answer.StatusCode != HttpStatusCode.Unauthorized || !authorized || !session.IsSignedIn)
        {
            return answer;
        }

        answer.Dispose();
        if (!await RenewAsync(cancellationToken))
        {
            session.End();
            throw new ApiException(401, null, []);
        }

        using HttpRequestMessage again = make();
        return await http.SendAsync(again, cancellationToken);
    }

    /// <summary>Renews the short token from the cookie; one renewal at a time, the others wait for it.</summary>
    private async Task<bool> RenewAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset before = session.AccessTokenExpiresAt;
        await _renewing.WaitAsync(cancellationToken);
        try
        {
            if (session.IsSignedIn && session.AccessTokenExpiresAt != before && session.AccessTokenExpiresAt - DateTimeOffset.UtcNow > TimeSpan.FromSeconds(30))
            {
                return true;
            }

            using HttpRequestMessage renew = Request(HttpMethod.Post, "v1/web/refresh", null, withCookie: true, authorized: false);
            using HttpResponseMessage answer = await http.SendAsync(renew, cancellationToken);
            if (!answer.IsSuccessStatusCode)
            {
                return false;
            }

            session.Start((await answer.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WebSessionResponse, cancellationToken))!);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        finally
        {
            _renewing.Release();
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content, bool withCookie, bool authorized)
    {
        HttpRequestMessage message = new(method, path) { Content = content };
        message.Headers.Add(PanelHeader, "1");
        if (authorized && session.AccessToken is string token)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        message.SetBrowserRequestCredentials(withCookie ? BrowserRequestCredentials.Include : BrowserRequestCredentials.Omit);
        message.SetBrowserRequestCache(BrowserRequestCache.NoStore);
        return message;
    }

    public void Dispose()
    {
        _renewing.Dispose();
        http.Dispose();
    }

    private static async Task ThrowIfFailedAsync(HttpResponseMessage answer, CancellationToken cancellationToken)
    {
        if (answer.IsSuccessStatusCode)
        {
            return;
        }

        string? code = null;
        List<string> details = [];
        try
        {
            using JsonDocument problem = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(cancellationToken));
            if (problem.RootElement.TryGetProperty("code", out JsonElement found) && found.ValueKind == JsonValueKind.String)
            {
                code = found.GetString();
            }

            if (problem.RootElement.TryGetProperty("details", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                details.AddRange(list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!));
            }
        }
        catch (JsonException)
        {
            // Not a problem document (a proxy's page): the status is all there is.
        }

        throw new ApiException((int)answer.StatusCode, code, details);
    }
}
