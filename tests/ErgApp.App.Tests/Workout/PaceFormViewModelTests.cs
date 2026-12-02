using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout.Editor;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class PaceFormViewModelTests
{
    private static readonly ErgActivity s_row = new(MachineType.RowErg);

    public PaceFormViewModelTests() => TestCulture.Use();

    [Fact]
    public void AWrittenPace_IsReadBack_AsTheSameTarget()
    {
        PaceTarget written = PaceTarget.Fixed(TimeSpan.FromSeconds(105), TimeSpan.FromSeconds(3));
        PaceFormViewModel form = new();

        form.Load(written);

        Assert.Equal(PaceMode.Fixed, form.Mode);
        Assert.Equal("1:45.0", form.Text);
        Assert.True(form.TryRead(s_row, out PaceTarget? read, out _));
        Assert.Equal(written, read);
    }

    [Fact]
    public void ThePaceFromThe2000m_IsReadAsSecondsOnTop()
    {
        PaceFormViewModel form = new();
        form.Load(PaceTarget.FromBest2K(TimeSpan.FromSeconds(-3)));

        Assert.Equal("-3", form.Text);
        Assert.Equal(AppResources.PaceOffsetUnit, form.Unit);
        Assert.True(form.TryRead(s_row, out PaceTarget? read, out _));
        Assert.Equal(PaceTarget.FromBest2K(TimeSpan.FromSeconds(-3)), read);
    }

    [Fact]
    public void AMarginOutOfBounds_IsRefusedWithTheReason()
    {
        PaceFormViewModel form = new();
        form.Load(PaceTarget.Fixed(TimeSpan.FromSeconds(110)));
        form.MarginText = "30";

        Assert.False(form.TryRead(s_row, out PaceTarget? read, out string? problem));
        Assert.Null(read);
        Assert.Contains("seconds", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyMachinesTakeAPace_AndTheBikeCountsPer1000m()
    {
        PaceFormViewModel form = new();
        form.Load(PaceTarget.Fixed(TimeSpan.FromSeconds(110)));

        form.Activity = ActivityKind.Run;
        Assert.False(form.ShowsValue);
        Assert.True(form.TryRead(new ManualActivity("Run"), out PaceTarget? none, out _));
        Assert.Null(none);

        form.Activity = ActivityKind.Bike;
        Assert.True(form.ShowsValue);
        Assert.Equal("/1000 m", form.Unit);
    }

    [Fact]
    public void NoPace_IsTheStart_AndReadsAsNone()
    {
        PaceFormViewModel form = new();

        Assert.Equal(PaceMode.None, form.Mode);
        Assert.True(form.TryRead(s_row, out PaceTarget? read, out _));
        Assert.Null(read);
    }
}
