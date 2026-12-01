using ErgApp.Application.Workouts;

namespace ErgApp.Application.Tests.Workouts;

public sealed class ErgConnectionRetryOptionsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithoutAttempts_Throws(int maxAttempts)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgConnectionRetryOptions(maxAttempts, TimeSpan.Zero));
    }

    [Fact]
    public void Constructor_WithNegativeDelay_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErgConnectionRetryOptions(3, TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void Default_LeavesTimeToWakeAMonitorThatFellAsleep()
    {
        Assert.Equal(6, ErgConnectionRetryOptions.Default.MaxAttempts);
        Assert.Equal(TimeSpan.FromSeconds(3), ErgConnectionRetryOptions.Default.DelayBetweenAttempts);
    }
}
