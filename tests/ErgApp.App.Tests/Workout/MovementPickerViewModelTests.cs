using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class MovementPickerViewModelTests
{
    public MovementPickerViewModelTests() => TestCulture.Use();

    [Theory]
    [InlineData("zancada", "Lunge")]
    [InlineData("Zancadas con saco", "Sandbag Lunges")]
    [InlineData("trineo", "Sled Push")]
    [InlineData("comba doble", "Double Under")]
    [InlineData("peso muerto", "Deadlift")]
    [InlineData("gambada", "Lunge")]
    [InlineData("fentes", "Lunge")]
    [InlineData("zanc", "Lunge")]
    [InlineData("burpee bar", "Burpee Over the Bar")]
    [InlineData("tank", "Tank Sled Push/Pull")]
    public void TheSearch_FindsTheMovement_InEnglishOrInTheBoxsWords(string typed, string name)
    {
        Movement movement = Movements.All.Single(candidate => candidate.Name == name);

        Assert.True(MovementSearch.Matches(typed, movement.Name, movement.Groups));
    }

    [Fact]
    public void TheSearch_DoesNotFindWhatWasNotTyped()
    {
        Movement wallBall = Movements.Find("wall_ball")!;

        Assert.False(MovementSearch.Matches("trineo", wallBall.Name, wallBall.Groups));
        Assert.True(MovementSearch.Matches("  ", wallBall.Name, wallBall.Groups));
        Assert.True(MovementSearch.Matches("hyrox", wallBall.Name, wallBall.Groups));
    }

    [Fact]
    public void Hyrox_ShowsTheWholeRaceInOrder_MachinesIncluded()
    {
        MovementPickerViewModel picker = new(_ => { });

        picker.Groups.Single(option => option.Label == "HYROX").ChooseCommand.Execute(null);

        Assert.Equal(
            [AppResources.ActivityRun, AppResources.ActivitySki, "Sled Push", "Sled Pull", "Burpee Broad Jump", AppResources.ActivityRow, "Farmers Carry", "Sandbag Lunges", "Wall Ball"],
            picker.Results.Select(result => result.Name));
        Assert.Equal(AppResources.MovementMachine, picker.Results[1].Detail);
    }

    [Fact]
    public void All_ShowsEachMovementOnce_ByName_AndTheSearchNarrowsIt()
    {
        MovementPickerViewModel picker = new(_ => { });
        int everything = picker.Results.Count;

        picker.SearchText = "sled";

        Assert.Equal(MovementPickerViewModel.MaximumResults, everything);
        Assert.Equal(["Sled Pull", "Sled Push", "Tank Sled Push/Pull"], picker.Results.Select(result => result.Name));
    }

    [Fact]
    public void ChoosingTheSkiErgOfDeka_SwitchesTheSegmentToTheSkiErg_AndAMovementBecomesTheStation()
    {
        SegmentComposerViewModel composer = new();
        composer.Activities[(int)ActivityKind.Other].ChooseCommand.Execute(null);
        composer.Picker.Groups.Single(option => option.Label == "DEKA").ChooseCommand.Execute(null);

        composer.Picker.Results.Single(result => result.Name == "Air Bike").ChooseCommand.Execute(null);
        (string? code, string unit, TargetKind target) airBike = (composer.SelectedMovement?.Code, composer.AmountUnit, composer.Target);
        composer.Picker.Results.Single(result => result.Name == AppResources.ActivitySki).ChooseCommand.Execute(null);

        Assert.Equal(("air_bike", "cal", TargetKind.Repetitions), airBike);
        Assert.Equal(ActivityKind.Ski, composer.Activity);
    }

    [Fact]
    public void AnAirBikeStation_IsWrittenInCalories()
    {
        WorkoutSegment airBike = new(new ManualActivity("Air Bike", "air_bike"), new RepsTarget(25));
        WorkoutSegment burpees = new(new ManualActivity("Burpee", "burpee"), new RepsTarget(20));

        Assert.Equal("25 cal", WorkoutFormat.Target(airBike));
        Assert.Equal(Localized.Format(AppResources.RepetitionsShort, 20), WorkoutFormat.Target(burpees));
        Assert.Equal(MachineType.SkiErg.ToString(), nameof(MachineType.SkiErg));
    }
}
