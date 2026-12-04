using Bunit;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Live;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Pages;

public sealed class LivePageTests
{
    private static readonly Guid s_session = Guid.NewGuid();

    private static Panel WithOneFreeSession()
    {
        Panel panel = new();
        string from = DateOnly.FromDateTime(DateTime.Today).AddDays(-42).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string to = DateOnly.FromDateTime(DateTime.Today).AddDays(14).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("live"), [Make.Summary(s_session)], ContractsJsonContext.Default.IReadOnlyListLiveSummaryResponse)
            .On(HttpMethod.Get, Panel.Box("wods/open"), [Make.Wod()], ContractsJsonContext.Default.IReadOnlyListWodResponse)
            .On(HttpMethod.Get, Panel.Box($"wods?from={from}&to={to}"), [], ContractsJsonContext.Default.IReadOnlyListWodResponse)
            .On(HttpMethod.Get, Panel.Box($"live/{s_session}"),
                Make.Live(s_session, athletes: [Make.Athlete(Guid.NewGuid(), "Ana", started: true, meters: 300)], inside: [Make.Entry(Guid.NewGuid(), "Bru")]),
                ContractsJsonContext.Default.LiveSnapshotResponse);
        return panel;
    }

    [Fact]
    public void EveryoneInside_IsInTheTable_ThoseNotTrainingYetSaidSo()
    {
        using Panel panel = WithOneFreeSession();
        using PanelPageContext context = new(panel);

        IRenderedComponent<ErgApp.Web.Pages.Live> page = context.Render<ErgApp.Web.Pages.Live>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("table tbody tr").Count));
        Assert.Contains("Bru", page.Find("tr.idle").TextContent, StringComparison.Ordinal);
        Assert.Contains("Dentro, sin empezar", page.Find("tr.idle").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(page.FindAll("p.muted"), paragraph => paragraph.TextContent.StartsWith("Aún no hay nadie", StringComparison.Ordinal));
    }

    [Fact]
    public void BackToAllSessions_ShowsTheListAndTheWayToOpenAnother()
    {
        using Panel panel = WithOneFreeSession();
        using PanelPageContext context = new(panel);
        IRenderedComponent<ErgApp.Web.Pages.Live> page = context.Render<ErgApp.Web.Pages.Live>();
        page.WaitForAssertion(() => page.Find("table"));

        page.FindAll("button").First(button => button.TextContent == "‹ Todos los directos").Click();

        page.WaitForAssertion(() => Assert.Contains("Directos abiertos", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Abrir un directo", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(panel.Server.Requests, request => request.Path.EndsWith("/close", StringComparison.Ordinal));
    }
}
