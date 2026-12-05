using ErgApp.App.Workout;

namespace ErgApp.App.Tests.Workout;

public sealed class PaceTraceTests
{
    private static readonly TimeSpan s_pace = TimeSpan.FromSeconds(110);

    [Fact]
    public void ItKeepsOnePointASecond_AndLeavesOutStandingStill()
    {
        PaceTrace trace = new();

        Assert.True(trace.Add(TimeSpan.FromSeconds(1), s_pace));
        Assert.False(trace.Add(TimeSpan.FromSeconds(1.4), s_pace));
        Assert.False(trace.Add(TimeSpan.FromSeconds(2), TimeSpan.Zero));
        Assert.False(trace.Add(TimeSpan.FromSeconds(2.5), TimeSpan.FromMinutes(12)));
        Assert.True(trace.Add(TimeSpan.FromSeconds(2), s_pace));

        Assert.Equal([1d, 2d], trace.Points.Select(point => point.Seconds));
    }

    [Fact]
    public void WhenTheMonitorStartsAgain_TheLineStartsAgain()
    {
        PaceTrace trace = new();
        trace.Add(TimeSpan.FromSeconds(30), s_pace);
        trace.Add(TimeSpan.FromSeconds(31), s_pace);

        trace.Add(TimeSpan.FromSeconds(2), s_pace);

        Assert.Equal(2d, Assert.Single(trace.Points).Seconds);
    }

    [Fact]
    public void ALongSegment_IsHalved_AndStaysUnderTheLimit()
    {
        PaceTrace trace = new();
        for (int second = 0; second < 3600; second++)
        {
            trace.Add(TimeSpan.FromSeconds(second), s_pace);
        }

        Assert.InRange(trace.Points.Count, PaceTrace.MaximumPoints / 2, PaceTrace.MaximumPoints);
        Assert.Equal(0d, trace.Points[0].Seconds, 0);
        Assert.InRange(trace.Points[^1].Seconds, 3500, 3599);
        Assert.True(trace.Points.Zip(trace.Points.Skip(1)).All(pair => pair.Second.Seconds > pair.First.Seconds));
    }

    [Fact]
    public void TheDrawingIsEmpty_UntilThereAreTwoPoints()
    {
        Assert.True(new PaceTraceDrawing([]).IsEmpty);
        Assert.True(new PaceTraceDrawing([new PacePoint(1, 110)]).IsEmpty);
        Assert.False(new PaceTraceDrawing([new PacePoint(1, 110), new PacePoint(2, 108)]).IsEmpty);
    }
}
