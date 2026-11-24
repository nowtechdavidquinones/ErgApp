using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Tests.Measures;

public sealed class PaceTests
{
    private static readonly Distance s_fiveHundredMeters = Distance.FromMeters(500);

    [Fact]
    public void Calculate_ScalesElapsedTimeToTheReferenceDistance()
    {
        Pace? pace = Pace.Calculate(Distance.FromMeters(2000), TimeSpan.FromMinutes(8), s_fiveHundredMeters);

        Assert.Equal(TimeSpan.FromMinutes(2), pace?.Time);
        Assert.Equal(s_fiveHundredMeters, pace?.ReferenceDistance);
    }

    [Fact]
    public void Calculate_WithZeroDistance_ReturnsNoPace()
    {
        Assert.Null(Pace.Calculate(Distance.Zero, TimeSpan.FromMinutes(1), s_fiveHundredMeters));
    }

    [Fact]
    public void Calculate_WithNegativeElapsedTime_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pace.Calculate(s_fiveHundredMeters, TimeSpan.FromSeconds(-1), s_fiveHundredMeters));
    }

    [Fact]
    public void Calculate_WithZeroReferenceDistance_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Pace.Calculate(s_fiveHundredMeters, TimeSpan.FromMinutes(1), Distance.Zero));
    }
}
