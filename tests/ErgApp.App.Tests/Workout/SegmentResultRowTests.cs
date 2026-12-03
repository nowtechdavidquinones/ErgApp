using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Workout;

public sealed class SegmentResultRowTests
{
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));

    public SegmentResultRowTests() => TestCulture.Use();

    [Fact]
    public void AMachineSegment_SaysHowTheStrokesWent_InKilos_WithItsRhythm_AndDrawsThePull()
    {
        double[] curve = [.. Enumerable.Range(0, StrokeTechnique.CurvePoints).Select(index => Math.Sin(index / 31.0 * Math.PI))];
        StrokeTechnique technique = new(42, 1.43, 520, 900, 990, TimeSpan.FromSeconds(0.8), TimeSpan.FromSeconds(1.92), 745, curve);

        SegmentResultRow row = SegmentResultRow.For(Result(technique));
        SegmentResultRow before = SegmentResultRow.For(Result(null));

        Assert.Equal(Localized.Format(AppResources.TechniqueLine, "1.43", "53", "92", "0.80", "1.92", "2.4"), row.Technique);
        Assert.True(row.HasForceCurve);
        Assert.False(before.HasTechnique);
        Assert.False(before.HasForceCurve);
    }

    private static SegmentResult Result(StrokeTechnique? technique)
        => new(s_row, DateTimeOffset.UnixEpoch, new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(98), 30, 28, 320, null) { Details = new SegmentDetails(42, technique: technique) });
}
