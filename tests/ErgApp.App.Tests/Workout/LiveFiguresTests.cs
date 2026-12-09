using ErgApp.App.Settings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class LiveFiguresTests
{
    public LiveFiguresTests() => TestCulture.Use();

    [Fact]
    public void NothingChosen_IsEveryFigureAsAlways_AndUnknownNamesFromANewerAppAreSkipped()
    {
        Assert.Equal(LiveFigures.All, LiveFigures.Read(null));
        Assert.Equal([LiveFigure.Watts, LiveFigure.HeartRate], LiveFigures.Read("Watts, Wobble,HeartRate,Watts"));
        Assert.Equal(LiveFigures.All, LiveFigures.Read("Wobble"));
        Assert.Equal("StrokeRate,Meters", LiveFigures.Write([LiveFigure.StrokeRate, LiveFigure.Meters, LiveFigure.StrokeRate]));
    }

    [Fact]
    public void TheCards_ShowTheChosenFigures_InOrder_FirstTwoLarge_AndFollowTheMonitor()
    {
        LiveWorkoutViewModel live = new();
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        live.Start(new WorkoutPlan(WorkoutPlanId.New(), "500 m", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included)));
        live.UseFigures([LiveFigure.Watts, LiveFigure.StrokeRate, LiveFigure.StrokeLength]);
        List<string?> changed = [];
        live.Tiles[0].PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        live.ShowSample(new ErgLiveSample(MachineType.RowErg, "PM5", new ErgSample(TimeSpan.FromSeconds(20), Distance.FromMeters(80), 26, 250, null)));

        Assert.Equal([LiveFigure.Watts, LiveFigure.StrokeRate, LiveFigure.StrokeLength], live.Tiles.Select(tile => tile.Figure));
        Assert.Equal([true, true, false], live.Tiles.Select(tile => tile.IsLarge));
        Assert.Equal(("250", "26"), (live.Tiles[0].Value, live.Tiles[1].Value));
        Assert.Contains("Value", changed);
        Assert.False(live.Tiles[2].IsShown);
        LiveFigureRowViewModel first = Assert.Single(live.TileRows);
        Assert.Equal((LiveFigure.Watts, LiveFigure.StrokeRate), (first.Left.Figure, first.Right!.Figure));

        live.ShowSample(new ErgLiveSample(MachineType.RowErg, "PM5", new ErgSample(TimeSpan.FromSeconds(22), Distance.FromMeters(90), 26, 250, null) { Stroke = new StrokeMetrics(1.42, 520, 900) }));

        Assert.Equal(2, live.TileRows.Count);
        Assert.Equal((LiveFigure.StrokeLength, false), (live.TileRows[1].Left.Figure, live.TileRows[1].HasRight));
    }

    [Fact]
    public void TheSettings_MoveAndHideFigures_SavingAsTheyChange_ButNeverTheLastOne()
    {
        LiveViewSettings settings = new(new MemoryPreferences());
        LiveFiguresViewModel figures = new(settings);

        LiveFigureOptionViewModel watts = figures.Options.Single(option => option.Figure == LiveFigure.Watts);
        watts.UpCommand.Execute(null);
        watts.UpCommand.Execute(null);
        watts.UpCommand.Execute(null);
        watts.UpCommand.Execute(null);
        foreach (LiveFigureOptionViewModel option in figures.Options.Where(option => option.Figure != LiveFigure.Watts).ToList())
        {
            option.IsShown = false;
        }

        watts.IsShown = false;

        Assert.Equal([LiveFigure.Watts], settings.Figures);
        Assert.True(watts.IsShown);
        Assert.Equal((1, true), (watts.Position, watts.IsLarge));
        Assert.False(watts.UpCommand.CanExecute(null));

        figures.ResetCommand.Execute(null);
        Assert.Equal(LiveFigures.All, settings.Figures);
    }

    private sealed class MemoryPreferences : IPreferences
    {
        private readonly Dictionary<string, object?> _values = [];

        public T Get<T>(string key, T defaultValue) => _values.TryGetValue(key, out object? value) && value is T typed ? typed : defaultValue;

        public void Set<T>(string key, T value) => _values[key] = value;

        public void Remove(string key) => _values.Remove(key);
    }
}
