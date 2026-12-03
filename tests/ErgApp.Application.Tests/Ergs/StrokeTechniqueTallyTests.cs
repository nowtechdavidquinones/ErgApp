using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;

namespace ErgApp.Application.Tests.Ergs;

public sealed class StrokeTechniqueTallyTests
{
    private static readonly int[] s_pull = [4, 40, 110, 170, 190, 160, 110, 60, 20, 3];

    [Fact]
    public void EachStrokeCountsOnce_ThoughSeveralSamplesShowIt_AndTheAveragesComeOut()
    {
        StrokeTechniqueTally tally = new();
        StrokeMetrics first = Stroke(1.40, 500, 850, drive: 0.8, recovery: 1.6);
        StrokeMetrics second = Stroke(1.44, 540, 950, drive: 0.8, recovery: 2.0);
        ForceCurve curve = ForceCurve.TryFrom(s_pull)!;

        tally.Observe(first, curve);
        tally.Observe(first, curve);
        tally.Observe(second, curve);
        StrokeTechnique technique = tally.Result()!;

        Assert.Equal(2, technique.Strokes);
        Assert.Equal(1.42, technique.DriveLengthMeters, 3);
        Assert.Equal((520, 900, 950), (technique.AverageForceNewtons, technique.PeakForceNewtons, technique.MaximumForceNewtons));
        Assert.Equal(TimeSpan.FromSeconds(1.8), technique.RecoveryTime);
        Assert.Equal(2.25, technique.RecoveryRatio!.Value, 3);
        Assert.Equal(StrokeTechnique.CurvePoints, technique.ForceCurve.Count);
        Assert.Equal(1, technique.ForceCurve.Max(), 3);
        Assert.True(technique.ForceCurve[0] < 0.1 && technique.ForceCurve[^1] < 0.1);
    }

    [Fact]
    public void TheStrokeBeforeTheSegment_IsNotCountedInIt_AndNoStrokesMeansNoTechnique()
    {
        StrokeTechniqueTally tally = new();
        StrokeMetrics before = Stroke(1.4, 500, 850, drive: 0.8, recovery: 1.6);
        tally.Observe(before, null);

        tally.Reset();
        StrokeTechnique? empty = tally.Result();
        tally.Observe(before, null);

        Assert.Null(empty);
        Assert.Null(tally.Result());
    }

    [Fact]
    public void ABrokenCurve_IsNotTaken()
    {
        Assert.Null(ForceCurve.TryFrom([4, 40, 110, 170]));
        Assert.Null(ForceCurve.TryFrom([150, 170, 190, 160, 110, 60, 20, 3]));
        Assert.Null(ForceCurve.TryFrom([0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.NotNull(ForceCurve.TryFrom(s_pull));
    }

    private static StrokeMetrics Stroke(double length, double force, double peak, double drive, double recovery)
        => new(length, force, peak) { DriveTime = TimeSpan.FromSeconds(drive), RecoveryTime = TimeSpan.FromSeconds(recovery), WorkJoules = force * length };
}
