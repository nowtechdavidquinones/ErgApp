using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

namespace ErgApp.Domain.Tests.Results;

public sealed class SegmentMeasurementTests
{
    private static readonly Distance s_fiveHundredMeters = Distance.FromMeters(500);
    private static readonly TimeSpan s_twoMinutes = TimeSpan.FromMinutes(2);

    [Fact]
    public void Constructor_WithZeroElapsedTime_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentMeasurement(s_fiveHundredMeters, TimeSpan.Zero, 30, 28, 200, null));
    }

    [Fact]
    public void Constructor_WithNegativeCalories_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentMeasurement(s_fiveHundredMeters, s_twoMinutes, -1, 28, 200, null));
    }

    [Fact]
    public void Constructor_WithNegativeStrokeRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentMeasurement(s_fiveHundredMeters, s_twoMinutes, 30, -1, 200, null));
    }

    [Fact]
    public void Constructor_WithNegativeWatts_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentMeasurement(s_fiveHundredMeters, s_twoMinutes, 30, 28, -1, null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void Constructor_WithNonPositiveHeartRate_Throws(int heartRate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SegmentMeasurement(s_fiveHundredMeters, s_twoMinutes, 30, 28, 200, heartRate));
    }

    [Fact]
    public void Constructor_WithoutHeartRate_KeepsItEmpty()
    {
        SegmentMeasurement measurement = new(s_fiveHundredMeters, s_twoMinutes, 30, 28, 200, null);

        Assert.Null(measurement.AverageHeartRate);
    }
}
