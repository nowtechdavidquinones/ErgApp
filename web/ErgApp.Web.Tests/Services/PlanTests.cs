using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Workouts;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Services;

public sealed class PlanTests
{
    [Fact]
    public void AWod_IsSummedUpAsTheAppWritesIt()
    {
        using Panel panel = new();
        WodResponse wod = Make.Wod(segments:
        [
            new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 1000),
            new WodSegmentDto(null, "Run", ResultTargets.Meters, 400, Movement: Movements.Run),
            new WodSegmentDto(null, "Toes to bar", ResultTargets.Repetitions, 15),
            new WodSegmentDto(ResultMachines.Bike, null, ResultTargets.Calories, 20),
        ]);

        Assert.Equal("Por tiempo · Remo 1.000 m + Correr 400 m + Toes to bar ×15 + Bici 20 cal", Plan.Summary(wod));
    }

    [Fact]
    public void AnAmrap_SaysItsMinutes()
    {
        using Panel panel = new();
        Assert.Equal("AMRAP 12:00", Plan.Scoring(ResultScorings.Amrap, 720_000));
    }

    [Fact]
    public void Running_IsSaidInThePanelsLanguage_TheCatalogueInTheBoxsEnglish()
    {
        using Panel panel = new(language: Language.Catalan);
        Assert.Equal("Córrer", Plan.MovementName(Movements.Run));
        Assert.Equal(Movements.All.First(movement => movement.Code != Movements.Run).Name, Plan.MovementName(Movements.All.First(movement => movement.Code != Movements.Run).Code));
        Language.Apply(Language.Spanish);
    }
}
