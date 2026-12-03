using System.Text.RegularExpressions;

using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed partial class MovementsTests
{
    [Fact]
    public void EveryMovement_HasOneCode_ThatTheServerTakes_AndANameAndAFamily()
    {
        Assert.Equal(Movements.All.Count, Movements.All.Select(movement => movement.Code).Distinct().Count());
        Assert.Equal(Movements.All.Count, Movements.All.Select(movement => movement.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(Movements.All, movement =>
        {
            Assert.Matches(CodePattern(), movement.Code);
            Assert.InRange(movement.Code.Length, 1, 32);
            Assert.False(string.IsNullOrWhiteSpace(movement.Name));
            Assert.NotEmpty(movement.Groups);
        });
    }

    [Fact]
    public void Hyrox_HasAllItsStationsOffTheMachines()
    {
        string[] stations = ["run", "sled_push", "sled_pull", "burpee_broad_jump", "farmers_carry", "sandbag_lunge", "wall_ball"];

        Assert.Equal(stations.Order(), Movements.Of(MovementGroup.Hyrox).Select(movement => movement.Code).Order());
    }

    [Fact]
    public void Deka_HasItsZonesOffTheMachines()
    {
        string[] zones = ["ram_reverse_lunge", "box_jump_over", "step_up", "med_ball_sit_up_throw", "farmers_carry", "air_bike", "dead_ball_wall_over", "tank_push_pull", "ram_burpee", "run"];

        Assert.Equal(zones.Order(), Movements.Of(MovementGroup.Deka).Select(movement => movement.Code).Order());
        Assert.Equal(MovementMeasure.Calories, Movements.Find("air_bike")!.Measure);
    }

    [Fact]
    public void AMovementInSeveralFamilies_IsStillOne()
    {
        Movement sled = Movements.Find("sled_push")!;

        Assert.Contains(sled, Movements.Of(MovementGroup.Hyrox));
        Assert.Contains(sled, Movements.Of(MovementGroup.Strongman));
        Assert.Single(Movements.Of(null), movement => movement.Code == "sled_push");
        Assert.Same(Movements.All, Movements.Of(null));
    }

    [GeneratedRegex("^[a-z][a-z_]*$")]
    private static partial Regex CodePattern();
}
