using Bunit;

using ErgApp.Web.Features.Live;
using ErgApp.Web.Features.Wods;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Web.Tests.Pages;

/// <summary>A page of the panel rendered as the browser would, on a signed-in panel against the fake server.</summary>
internal sealed class PanelPageContext : BunitContext
{
    public PanelPageContext(Panel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        Panel = panel;
        Services.AddSingleton(panel.Session);
        Services.AddSingleton(panel.Api);
        Services.AddTransient<LiveDesk>();
        Services.AddTransient<WeekPlanner>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public Panel Panel { get; }
}
