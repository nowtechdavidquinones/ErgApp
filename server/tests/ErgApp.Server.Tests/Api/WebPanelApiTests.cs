using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Server.Tests.Api;

/// <summary>
/// The coach's web panel: only staff get in, the long session stays in a cookie the page cannot read, and only the
/// panel's origin, with its header, may renew it.
/// </summary>
public sealed class WebPanelApiTests
{
    private const string Origin = "https://coach.splitbox.example.com";

    private static ServerFactory Server() => new(new Dictionary<string, string?> { ["Web:Origin"] = Origin });

    [Fact]
    public async Task ACoach_GetsIn_WithTheSessionInAnHttpOnlyCookie_AndOnlyTheAccessTokenInTheBody()
    {
        using ServerFactory server = Server();
        await PeopleAsync(server);

        HttpResponseMessage signedIn = await SignInAsync(server, "coach@box.com");
        string body = await signedIn.Content.ReadAsStringAsync();
        WebSessionResponse session = (await signedIn.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WebSessionResponse))!;
        string cookie = signedIn.Headers.GetValues("Set-Cookie").Single(header => header.StartsWith("__Host-splitbox-web=", StringComparison.Ordinal));
        HttpResponseMessage me = await server.CreateClient().WithToken(session.AccessToken).GetAsync(new Uri("/v1/me", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store", signedIn.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task AnAthlete_DoesNotGetIn_AndKeepsNoSession()
    {
        using ServerFactory server = Server();
        await PeopleAsync(server);

        HttpResponseMessage refused = await SignInAsync(server, "ana@box.com");
        HttpResponseMessage noHeader = await server.CreateClient().PostAsJsonAsync("/v1/web/sign-in", new WebSignInRequest("coach@box.com", ApiClient.GoodPassword), ContractsJsonContext.Default.WebSignInRequest);
        HttpResponseMessage wrong = await SignInAsync(server, "coach@box.com", "not-the-password");

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(ErrorCodes.WebStaffOnly, await ApiClient.CodeOfAsync(refused));
        Assert.DoesNotContain(refused.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? set) ? set : [], header => header.StartsWith("__Host-splitbox-web=", StringComparison.Ordinal) && !header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.Forbidden, noHeader.StatusCode);
        Assert.Equal(ErrorCodes.InvalidCredentials, await ApiClient.CodeOfAsync(wrong));
    }

    [Fact]
    public async Task TheCookieRenewsTheSessionOnce_OnlyWithTheHeader_AndSigningOutEndsIt()
    {
        using ServerFactory server = Server();
        await PeopleAsync(server);
        HttpResponseMessage signedIn = await SignInAsync(server, "coach@box.com");
        string first = CookieOf(signedIn);

        HttpResponseMessage withoutHeader = await RefreshAsync(server, first, header: false);
        HttpResponseMessage renewed = await RefreshAsync(server, first);
        string second = CookieOf(renewed);
        HttpResponseMessage reused = await RefreshAsync(server, first);
        HttpResponseMessage none = await RefreshAsync(server, null);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutHeader.StatusCode);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.NotEqual(first, second);
        Assert.NotEqual(HttpStatusCode.OK, reused.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);

        HttpResponseMessage again = await SignInAsync(server, "coach@box.com");
        WebSessionResponse session = (await again.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WebSessionResponse))!;
        using HttpRequestMessage signOut = new(HttpMethod.Post, "/v1/web/sign-out");
        signOut.Headers.Add("X-Splitbox-Web", "1");
        signOut.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
        HttpResponseMessage left = await server.CreateClient().SendAsync(signOut);
        HttpResponseMessage afterLeaving = await RefreshAsync(server, CookieOf(again));

        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, afterLeaving.StatusCode);
    }

    [Fact]
    public async Task ATemporaryPassword_IsChangedFromThePanel_WhichKeepsItsCookie()
    {
        using ServerFactory server = Server();
        (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
        CreatedMemberResponse coach = await server.AddMemberAsync(boxId, manager.AccessToken, "coach@box.com", isCoach: true);

        HttpResponseMessage first = await SignInAsync(server, "coach@box.com", coach.TemporaryPassword!);
        WebSessionResponse temporary = (await first.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WebSessionResponse))!;
        using HttpRequestMessage change = new(HttpMethod.Put, "/v1/web/password")
        {
            Content = JsonContent.Create(new ChangePasswordRequest(coach.TemporaryPassword!, ApiClient.GoodPassword), ContractsJsonContext.Default.ChangePasswordRequest),
        };
        change.Headers.Add("X-Splitbox-Web", "1");
        change.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", temporary.AccessToken);
        HttpResponseMessage changed = await server.CreateClient().SendAsync(change);
        WebSessionResponse after = (await changed.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WebSessionResponse))!;
        HttpResponseMessage renewed = await RefreshAsync(server, CookieOf(changed));

        Assert.True(temporary.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.False(after.MustChangePassword);
        Assert.DoesNotContain("refreshToken", await changed.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
    }

    [Fact]
    public async Task OnlyThePanelsOrigin_MayCallTheApiFromABrowser()
    {
        using ServerFactory server = Server();

        HttpResponseMessage panel = await PreflightAsync(server, Origin);
        HttpResponseMessage other = await PreflightAsync(server, "https://evil.example.com");

        Assert.Equal(Origin, panel.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", panel.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        Assert.False(other.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static async Task PeopleAsync(ServerFactory server)
    {
        (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
        CreatedMemberResponse coach = await server.AddMemberAsync(boxId, manager.AccessToken, "coach@box.com", isCoach: true);
        CreatedMemberResponse athlete = await server.AddMemberAsync(boxId, manager.AccessToken, "ana@box.com");
        await server.FirstSignInAsync("coach@box.com", coach.TemporaryPassword!);
        await server.FirstSignInAsync("ana@box.com", athlete.TemporaryPassword!);
    }

    private static async Task<HttpResponseMessage> SignInAsync(ServerFactory server, string email, string? password = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/v1/web/sign-in")
        {
            Content = JsonContent.Create(new WebSignInRequest(email, password ?? ApiClient.GoodPassword), ContractsJsonContext.Default.WebSignInRequest),
        };
        request.Headers.Add("X-Splitbox-Web", "1");
        return await server.CreateClient().SendAsync(request);
    }

    private static async Task<HttpResponseMessage> RefreshAsync(ServerFactory server, string? cookie, bool header = true)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/v1/web/refresh");
        if (header)
        {
            request.Headers.Add("X-Splitbox-Web", "1");
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"__Host-splitbox-web={cookie}");
        }

        return await server.CreateClient().SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PreflightAsync(ServerFactory server, string origin)
    {
        using HttpRequestMessage request = new(HttpMethod.Options, "/v1/web/refresh");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "x-splitbox-web");
        return await server.CreateClient().SendAsync(request);
    }

    private static string CookieOf(HttpResponseMessage response)
    {
        string header = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("__Host-splitbox-web=", StringComparison.Ordinal));
        return header["__Host-splitbox-web=".Length..header.IndexOf(';', StringComparison.Ordinal)];
    }
}
