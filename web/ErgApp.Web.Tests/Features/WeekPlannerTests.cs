using System.Globalization;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Features.Wods;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class WeekPlannerTests
{
    [Theory]
    [InlineData("2026-12-04", "2026-11-30")]
    [InlineData("2026-12-06", "2026-11-30")]
    [InlineData("2026-11-30", "2026-11-30")]
    public void AWeek_RunsMondayToSunday(string day, string monday)
        => Assert.Equal(DateOnly.Parse(monday, CultureInfo.InvariantCulture), WeekPlanner.MondayOf(DateOnly.Parse(day, CultureInfo.InvariantCulture)));

    [Fact]
    public async Task TheWeeksWods_ComeDailyFirst_AndADayWithoutOneIsNoticed()
    {
        using Panel panel = new();
        DateOnly friday = new(2026, 12, 4);
        WodResponse extra = Make.Wod("Extra", friday, WodKinds.Extra);
        WodResponse daily = Make.Wod("Diario", friday);
        panel.Server.On(HttpMethod.Get, Panel.Box("wods?from=2026-11-30&to=2026-12-06"), [extra, daily], ContractsJsonContext.Default.IReadOnlyListWodResponse);
        WeekPlanner planner = new(panel.Api, panel.Session);
        planner.ShowWeekOf("2026-12-04");

        await planner.LoadAsync();

        Assert.Equal(["Diario", "Extra"], planner.On(friday).Select(wod => wod.Title));
        Assert.True(planner.HasDaily(friday));
        Assert.False(planner.HasDaily(friday.AddDays(1)));
        Assert.Equal(7, planner.Days.Count());
    }

    [Fact]
    public async Task Deleting_AsksTheServer_AndReloadsTheWeek()
    {
        using Panel panel = new();
        WodResponse wod = Make.Wod("Borrable", new DateOnly(2026, 12, 4));
        panel.Server
            .On(HttpMethod.Get, Panel.Box("wods?from=2026-11-30&to=2026-12-06"), [wod], ContractsJsonContext.Default.IReadOnlyListWodResponse)
            .Empty(HttpMethod.Delete, Panel.Box($"wods/{wod.Id}"));
        WeekPlanner planner = new(panel.Api, panel.Session);
        planner.ShowWeekOf("2026-12-04");
        planner.Confirming = wod.Id;

        await planner.DeleteAsync(wod);

        Assert.Null(planner.Confirming);
        Assert.Equal(1, panel.Server.Count(HttpMethod.Delete, Panel.Box($"wods/{wod.Id}")));
        Assert.Equal(1, panel.Server.Count(HttpMethod.Get, Panel.Box("wods?from=2026-11-30&to=2026-12-06")));
    }

    [Fact]
    public async Task MovingAWeek_LoadsThatWeek_AndAFailureIsSaid()
    {
        using Panel panel = new();
        WeekPlanner planner = new(panel.Api, panel.Session);
        planner.ShowWeekOf("2026-12-04");

        await planner.MoveAsync(1);

        Assert.Equal(new DateOnly(2026, 12, 7), planner.Monday);
        Assert.Equal("No existe o ya no está.", planner.Problem);
    }
}
