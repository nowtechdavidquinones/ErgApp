using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;

namespace ErgApp.App.Tests.Settings;

public sealed class LocalizedCountTests
{
    public LocalizedCountTests() => TestCulture.Use();

    [Fact]
    public void ACount_TakesTheSingularForOne_AndThePluralOtherwise()
    {
        Assert.Equal("1 athlete", Localized.Count(AppResources.StatsAthletes, 1));
        Assert.Equal("4 athletes", Localized.Count(AppResources.StatsAthletes, 4));
        Assert.Equal("1 week · 1 session", $"{Localized.Count(AppResources.PlanWeeksCount, 1)} · {Localized.Count(AppResources.PlanSessionsCount, 1)}");
    }
}
