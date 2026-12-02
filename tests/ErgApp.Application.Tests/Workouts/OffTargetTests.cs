using ErgApp.Application.Workouts;

namespace ErgApp.Application.Tests.Workouts;

public sealed class OffTargetTests
{
    private static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void TheFirstSecondsOfASegment_AreLeftToSettle()
    {
        OffTargetTimer timer = new();

        Assert.All(Enumerable.Range(0, 10), second => Assert.False(timer.Observe(Seconds(second), offTarget: true)));
    }

    [Fact]
    public void BeingOffForAFewSeconds_IsToldOnce_AndAgainOnlyAfterComingBack()
    {
        OffTargetTimer timer = new();

        Assert.False(timer.Observe(Seconds(10), offTarget: true));
        Assert.False(timer.Observe(Seconds(14), offTarget: true));
        Assert.True(timer.Observe(Seconds(15), offTarget: true));
        Assert.False(timer.Observe(Seconds(16), offTarget: true));
        Assert.False(timer.Observe(Seconds(30), offTarget: true));

        Assert.False(timer.Observe(Seconds(31), offTarget: false));
        Assert.False(timer.Observe(Seconds(32), offTarget: true));
        Assert.True(timer.Observe(Seconds(37), offTarget: true));
    }

    [Fact]
    public void TheCadence_IsOffBeyondTwoStrokesEitherSide_AndNotBeforeTheFirstStroke()
    {
        RateWatch watch = new(24);

        Assert.False(watch.Observe(Seconds(12), 26).Off);
        Assert.False(watch.Observe(Seconds(12), 22).Off);
        Assert.True(watch.Observe(Seconds(12), 27).Off);
        Assert.True(watch.Observe(Seconds(12), 21).Off);
        Assert.False(watch.Observe(Seconds(12), 0).Off);
    }

    [Fact]
    public void ACadenceOffForAFewSeconds_IsToldOnce()
    {
        RateWatch watch = new(20);

        Assert.Equal((true, false), watch.Observe(Seconds(11), 26));
        Assert.Equal((true, true), watch.Observe(Seconds(16), 26));
        Assert.Equal((true, false), watch.Observe(Seconds(17), 26));
    }
}
