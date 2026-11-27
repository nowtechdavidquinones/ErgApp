using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5IntervalCounterTests
{
    [Fact]
    public void WhenThePm5KeepsAdding_TakesAwayWhatEarlierIntervalsDid()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        Assert.Equal(30, counter.InCurrentInterval(30));

        counter.CloseInterval(30);

        Assert.Equal(0.5, counter.InCurrentInterval(30.5));
        Assert.Equal(12, counter.InCurrentInterval(42));
    }

    [Fact]
    public void WhenThePm5StartsAgainAtEachInterval_ShowsItsOwnFigure()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        counter.InCurrentInterval(30);
        counter.CloseInterval(30);

        Assert.Equal(0.25, counter.InCurrentInterval(0.25));
        Assert.Equal(45, counter.InCurrentInterval(45));
    }

    [Fact]
    public void WhenTheIntervalClosesAfterThePm5AlreadyRestarted_StillShowsItsOwnFigure()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        counter.InCurrentInterval(30);
        counter.InCurrentInterval(0.25);

        counter.CloseInterval(30);

        Assert.Equal(0.5, counter.InCurrentInterval(0.5));
    }

    [Fact]
    public void Restart_ForgetsTheEarlierPiece()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        counter.InCurrentInterval(30);
        counter.InCurrentInterval(0);

        counter.Restart();
        counter.CloseInterval(30);

        Assert.Equal(5, counter.InCurrentInterval(35));
    }

    [Fact]
    public void NeverGoesBelowZero()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        counter.CloseInterval(30);

        Assert.Equal(0, counter.InCurrentInterval(29.8));
    }

    [Fact]
    public void AfterARestThePm5Counted_TakesAwayWhatTheTotalGrewDuringIt()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        counter.InCurrentInterval(30);
        counter.CloseInterval(30);
        counter.StartRest();

        counter.ResumeAfterRest(60);

        Assert.Equal(5, counter.InCurrentInterval(65));
        counter.CloseInterval(60);
        Assert.Equal(2, counter.InCurrentInterval(92));
    }

    [Fact]
    public void WhenTheTotalIsBackNearZeroAfterARest_ThePm5RestartsItAtEachInterval()
    {
        Pm5IntervalCounter counter = new(tolerance: 1);
        counter.InCurrentInterval(30);
        counter.CloseInterval(30);
        counter.StartRest();

        counter.ResumeAfterRest(0);

        Assert.Equal(4, counter.InCurrentInterval(4));
    }
}
