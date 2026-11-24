using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Tests.Workouts;

public sealed class SegmentTargetTests
{
    [Fact]
    public void DistanceTarget_WithZeroDistance_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DistanceTarget(Distance.Zero));
    }

    [Fact]
    public void DistanceTarget_WithSameDistance_AreEqual()
    {
        Assert.Equal(new DistanceTarget(Distance.FromMeters(500)), new DistanceTarget(Distance.FromMeters(500)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void TimeTarget_WithNonPositiveDuration_Throws(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeTarget(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void TimeTarget_KeepsDuration()
    {
        TimeTarget target = new(TimeSpan.FromMinutes(2));

        Assert.Equal(TimeSpan.FromMinutes(2), target.Duration);
    }
}
