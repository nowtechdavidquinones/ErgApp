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
        Assert.True(form.TryRead(s_row, out PaceTarget? read, out _, out _));
        Assert.Equal(written, read);
    }

    [Fact]
    public void ThePaceFromThe2000m_IsReadAsSecondsOnTop()
    {
        PaceFormViewModel form = new();
        form.Load(PaceTarget.FromBest2K(TimeSpan.FromSeconds(-3)));

        Assert.Equal("-3", form.Text);
        Assert.Equal(AppResources.PaceOffsetUnit, form.Unit);
        Assert.True(form.TryRead(s_row, out PaceTarget? read, out _, out _));
        Assert.Equal(PaceTarget.FromBest2K(TimeSpan.FromSeconds(-3)), read);
    }

    [Fact]
    public void AMarginOutOfBounds_IsRefusedWithTheReason()
    {
        PaceFormViewModel form = new();
        form.Load(PaceTarget.Fixed(TimeSpan.FromSeconds(110)));
        form.MarginText = "30";

        Assert.False(form.TryRead(s_row, out PaceTarget? read, out _, out string? problem));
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
        Assert.True(form.TryRead(new ManualActivity("Run"), out PaceTarget? none, out _, out _));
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
        Assert.True(form.TryRead(s_row, out PaceTarget? read, out _, out _));
        Assert.Null(read);
    }

    [Fact]
    public void WattsWrittenDown_AreReadBack_AsTheSamePower_AndNoPace()
    {
        PowerTarget written = PowerTarget.Fixed(220, 8);
        PaceFormViewModel form = new();

        form.Load(null, written);

        Assert.Equal((PaceMode.Watts, "220", "8"), (form.Mode, form.Text, form.MarginText));
        Assert.Equal((AppResources.PowerWattsUnit, AppResources.PowerMarginUnit, true), (form.Unit, form.MarginUnit, form.IsPower));
        Assert.True(form.TryRead(s_row, out PaceTarget? pace, out PowerTarget? power, out _));
        Assert.Null(pace);
        Assert.Equal(written, power);
    }

    [Fact]
    public void AShareOfTheFtp_IsReadBack_AsTheSamePower()
    {
        PaceFormViewModel form = new();
        form.Load(null, PowerTarget.FromFtp(85));

        Assert.Equal((PaceMode.FromFtp, "85", "5"), (form.Mode, form.Text, form.MarginText));
        Assert.Equal(AppResources.PowerFtpUnit, form.Unit);
        Assert.True(form.TryRead(s_row, out _, out PowerTarget? power, out _));
        Assert.Equal(PowerTarget.FromFtp(85), power);
    }

    [Fact]
    public void GoingFromAPaceToAPower_StartsTheValueAndMarginAgain_InTheirOwnUnits()
    {
        PaceFormViewModel form = new();
        form.Load(PaceTarget.Fixed(TimeSpan.FromSeconds(105), TimeSpan.FromSeconds(3)));

        form.Modes[(int)PaceMode.Watts].ChooseCommand.Execute(null);
        string afterWatts = form.Text + "|" + form.MarginText;
        form.Text = "250";
        form.Modes[(int)PaceMode.FromFtp].ChooseCommand.Execute(null);
        string keptForFtp = form.Text + "|" + form.MarginText;
        form.Modes[(int)PaceMode.Fixed].ChooseCommand.Execute(null);

        Assert.Equal("|5", afterWatts);
        Assert.Equal("250|5", keptForFtp);
        Assert.Equal(("", "2", AppResources.PaceMarginUnit), (form.Text, form.MarginText, form.MarginUnit));
    }

    [Fact]
    public void ImpossibleWattsOrMargin_AreRefusedWithTheReason()
    {
        PaceFormViewModel form = new();
        form.Load(null, PowerTarget.Fixed(200));

        form.Text = "5000";
        Assert.False(form.TryRead(s_row, out _, out PowerTarget? tooMuch, out string? wattsProblem));
        form.Text = "200";
        form.MarginText = "40";
        Assert.False(form.TryRead(s_row, out _, out _, out string? marginProblem));
        form.Modes[(int)PaceMode.FromFtp].ChooseCommand.Execute(null);
        form.MarginText = "5";
        form.Text = "300";
        Assert.False(form.TryRead(s_row, out _, out _, out string? ftpProblem));

        Assert.Null(tooMuch);
        Assert.Contains("watts", wattsProblem, StringComparison.Ordinal);
        Assert.Contains("%", marginProblem, StringComparison.Ordinal);
        Assert.Contains("FTP", ftpProblem, StringComparison.Ordinal);
    }
}
