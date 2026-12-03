using ErgApp.Domain.Results;

namespace ErgApp.Domain.Tests.Results;

public sealed class StrokeTechniqueTests
{
    [Fact]
    public void TheRhythm_IsTheRecoveryForEachSecondOfDrive_AndTheHardestPullIsNeverBelowTheUsualPeak()
    {
        StrokeTechnique technique = new(30, 1.42, 520, 900, 850, TimeSpan.FromSeconds(0.8), TimeSpan.FromSeconds(1.6), 740);

        Assert.Equal(2, technique.RecoveryRatio!.Value, 3);
        Assert.Equal(900, technique.MaximumForceNewtons);
        Assert.Empty(technique.ForceCurve);
        Assert.False(new SegmentDetails(technique: technique).IsEmpty);
    }

    [Fact]
    public void WithoutStrokesOrWithACurveOfAnotherShape_ItIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StrokeTechnique(0, 1.4, 500, 800, 800, TimeSpan.Zero, TimeSpan.Zero, 0));
        Assert.Throws<ArgumentException>(() => new StrokeTechnique(3, 1.4, 500, 800, 800, TimeSpan.Zero, TimeSpan.Zero, 0, [0.1, 0.5, 1]));
        Assert.Null(new StrokeTechnique(3, 1.4, 500, 800, 800, TimeSpan.Zero, TimeSpan.Zero, 0).RecoveryRatio);
    }
}
