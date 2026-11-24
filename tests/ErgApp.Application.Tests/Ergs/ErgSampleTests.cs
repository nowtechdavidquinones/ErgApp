using ErgApp.Application.Ergs;
using ErgApp.Domain.Measures;

namespace ErgApp.Application.Tests.Ergs;

public sealed class ErgSampleTests
{
    private static readonly Distance s_distance = Distance.FromMeters(120);

    [Fact]
    public void Constructor_WithNegativeElapsedTime_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgSample(TimeSpan.FromSeconds(-1), s_distance, 28, 200, null));
    }

    [Fact]
    public void Constructor_WithNegativeStrokeRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgSample(TimeSpan.FromSeconds(30), s_distance, -1, 200, null));
    }

    [Fact]
    public void Constructor_WithNegativeWatts_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgSample(TimeSpan.FromSeconds(30), s_distance, 28, -1, null));
    }

    [Fact]
    public void Constructor_WithZeroHeartRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgSample(TimeSpan.FromSeconds(30), s_distance, 28, 200, 0));
    }

    [Fact]
    public void Constructor_AtTheStart_AcceptsZeroValues()
    {
        ErgSample sample = new(TimeSpan.Zero, Distance.Zero, 0, 0, null);

        Assert.Equal(TimeSpan.Zero, sample.ElapsedTime);
    }
}
