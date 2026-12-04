using System.Net;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Services;

public sealed class ApiTests
{
    [Fact]
    public async Task EveryRequest_SaysItIsThePanel_AndCarriesTheShortToken()
    {
        using Panel panel = new();
        panel.Server.On(HttpMethod.Get, "v1/me", panel.Account, ContractsJsonContext.Default.AccountResponse);

        await panel.Api.LoadAccountAsync();

        (HttpMethod method, string path, string? token, bool header, _) = Assert.Single(panel.Server.Requests);
        Assert.Equal((HttpMethod.Get, "v1/me", "token-1", true), (method, path, token, header));
    }

    [Fact]
    public async Task AnExpiredToken_IsRenewedFromTheCookieOnce_AndTheRequestRepeated()
    {
        using Panel panel = new();
        int calls = 0;
        panel.Server
            .On(HttpMethod.Get, "v1/me", request => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : FakeServer.Json(panel.Account, ContractsJsonContext.Default.AccountResponse))
            .On(HttpMethod.Post, "v1/web/refresh", new WebSessionResponse("token-2", DateTimeOffset.UtcNow.AddMinutes(15), false), ContractsJsonContext.Default.WebSessionResponse);

        await panel.Api.LoadAccountAsync();

        Assert.Equal(["v1/me", "v1/web/refresh", "v1/me"], panel.Server.Requests.Select(request => request.Path));
        Assert.Equal(("token-1", null, "token-2"), (panel.Server.Requests[0].Token, panel.Server.Requests[1].Token, panel.Server.Requests[2].Token));
        Assert.Equal("token-2", panel.Session.AccessToken);
    }

    [Fact]
    public async Task WhenTheCookieIsNoGoodEither_ThePanelSignsOut()
    {
        using Panel panel = new();
        panel.Server
            .On(HttpMethod.Get, "v1/me", _ => new HttpResponseMessage(HttpStatusCode.Unauthorized))
            .Problem(HttpMethod.Post, "v1/web/refresh", HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);

        ApiException refused = await Assert.ThrowsAsync<ApiException>(() => panel.Api.LoadAccountAsync());

        Assert.True(refused.IsSignedOut);
        Assert.False(panel.Session.IsSignedIn);
    }

    [Fact]
    public async Task ARefusal_BringsItsCodeAndFields()
    {
        using Panel panel = new();
        panel.Server.Problem(HttpMethod.Post, Panel.Box("wods"), HttpStatusCode.BadRequest, ErrorCodes.InvalidWod, "title", "segments");

        ApiException refused = await Assert.ThrowsAsync<ApiException>(() => panel.Api.SendAsync(HttpMethod.Post, Panel.Box("wods")));

        Assert.Equal((400, ErrorCodes.InvalidWod), (refused.Status, refused.Code));
        Assert.Equal(["title", "segments"], refused.Details);
    }

    [Fact]
    public async Task SigningIn_StartsTheSession_AndAskWhoTheyAre()
    {
        using Panel panel = new();
        panel.Session.End();
        panel.Server
            .On(HttpMethod.Post, "v1/web/sign-in", new WebSessionResponse("fresh", DateTimeOffset.UtcNow.AddMinutes(15), true), ContractsJsonContext.Default.WebSessionResponse)
            .On(HttpMethod.Get, "v1/me", panel.Account, ContractsJsonContext.Default.AccountResponse);

        await panel.Api.SignInAsync("coach@box.com", "una-buena-clave");

        Assert.Equal(("fresh", true, "Marta"), (panel.Session.AccessToken, panel.Session.MustChangePassword, panel.Session.Account!.DisplayName));
        Assert.Contains("\"email\":\"coach@box.com\"", panel.Server.Requests[0].Body, StringComparison.Ordinal);
        Assert.Null(panel.Server.Requests[0].Token);
    }

    [Fact]
    public async Task SigningOut_EndsLocally_EvenWithoutTheServer()
    {
        using Panel panel = new();

        await panel.Api.SignOutAsync();

        Assert.False(panel.Session.IsSignedIn);
    }
}
