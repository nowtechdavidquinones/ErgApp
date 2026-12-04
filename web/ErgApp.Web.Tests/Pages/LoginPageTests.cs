using System.Net;

using Bunit;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Web.Pages;
using ErgApp.Web.Tests.Support;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Web.Tests.Pages;

public sealed class LoginPageTests
{
    [Fact]
    public void AnAthlete_IsToldThePanelIsForStaff_AndStaysOnTheSignIn()
    {
        using Panel panel = new();
        panel.Session.End();
        panel.Server.Problem(HttpMethod.Post, "v1/web/sign-in", HttpStatusCode.Forbidden, ErrorCodes.WebStaffOnly);
        using PanelPageContext context = new(panel);
        IRenderedComponent<Login> page = context.Render<Login>();

        page.Find("input[type=email]").Change("ana@box.com");
        page.Find("input[type=password]").Change("su-clave-de-atleta");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("El panel web es para coaches y gestores de un box. Los atletas entrenan desde la app.", page.Find("[role=alert]").TextContent));
        Assert.EndsWith("/", context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ATemporaryPassword_GoesStraightToChangingIt()
    {
        using Panel panel = new();
        panel.Session.End();
        panel.Server
            .On(HttpMethod.Post, "v1/web/sign-in", new WebSessionResponse("t", DateTimeOffset.UtcNow.AddMinutes(15), true), ContractsJsonContext.Default.WebSessionResponse)
            .On(HttpMethod.Get, "v1/me", panel.Account, ContractsJsonContext.Default.AccountResponse);
        using PanelPageContext context = new(panel);
        IRenderedComponent<Login> page = context.Render<Login>();

        page.Find("input[type=email]").Change("coach@box.com");
        page.Find("input[type=password]").Change("temporal-123");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.EndsWith("/password", context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void ThePage_SpeaksThePanelsLanguage()
    {
        using Panel panel = new(language: ErgApp.Web.Services.Language.French);
        panel.Session.End();
        using PanelPageContext context = new(panel);

        IRenderedComponent<Login> page = context.Render<Login>();

        Assert.Equal("Se connecter", page.Find("h1").TextContent);
        ErgApp.Web.Services.Language.Apply(ErgApp.Web.Services.Language.Spanish);
    }
}
