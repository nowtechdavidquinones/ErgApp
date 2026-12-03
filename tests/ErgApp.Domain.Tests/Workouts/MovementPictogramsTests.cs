using System.Text.Json;

using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

/// <summary>
/// The box screen draws each station with the pictogram of its movement code (server/.../Tv/moves.json): every
/// pictogram and every code drawn as another one must be a movement of this catalogue, or the screen never shows it.
/// </summary>
public sealed class MovementPictogramsTests
{
    [Fact]
    public void EveryPictogram_IsOfAMovementOfTheCatalogue_AndEveryHyroxStationHasItsOwn()
    {
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(PosesPath()));
        string[] drawn = [.. file.RootElement.GetProperty("moves").EnumerateObject().Select(move => move.Name)];
        (string Code, string DrawnAs)[] aliases = [.. file.RootElement.GetProperty("aliases").EnumerateObject().Select(alias => (alias.Name, alias.Value.GetString()!))];

        Assert.Contains("generic", drawn);
        Assert.All(drawn.Where(code => code != "generic"), code => Assert.NotNull(Movements.Find(code)));
        Assert.All(aliases, alias =>
        {
            Assert.NotNull(Movements.Find(alias.Code));
            Assert.Contains(alias.DrawnAs, drawn);
            Assert.DoesNotContain(alias.Code, drawn);
        });
        Assert.All(Movements.Of(MovementGroup.Hyrox), station => Assert.Contains(station.Code, drawn));
        Assert.True(drawn.Length - 1 >= 20, "The twenty movements boxes use most have their own pictogram.");
    }

    private static string PosesPath()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "server", "src", "ErgApp.Server.Api", "Tv", "moves.json");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException("The screen's pictogram poses (moves.json) are not in this repository.");
    }
}
