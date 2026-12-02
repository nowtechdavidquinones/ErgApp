using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Tests.Measures;

public sealed class HeartRateZonesTests
{
    [Theory]
    [InlineData(100, 1)]
    [InlineData(119, 1)]
    [InlineData(120, 2)]
    [InlineData(139, 2)]
    [InlineData(140, 3)]
    [InlineData(160, 4)]
    [InlineData(180, 5)]
    [InlineData(210, 5)]
    public void TheZone_IsByShareOfTheMaximum(int heartRate, int zone)
        => Assert.Equal(zone, HeartRateZones.ZoneOf(heartRate, 200));

    [Theory]
    [InlineData(40, 180)]
    [InlineData(5, 215)]
    [InlineData(110, HeartRateZones.LowestMaximum)]
    [InlineData(-20, HeartRateZones.HighestMaximum)]
    public void TheEstimate_Is220MinusTheAge_WithinSensibleBounds(int age, int maximum)
        => Assert.Equal(maximum, HeartRateZones.EstimatedMaximum(age));

    [Fact]
    public void OnlyASensibleMaximum_IsAccepted()
    {
        Assert.False(HeartRateZones.IsSensibleMaximum(119));
        Assert.True(HeartRateZones.IsSensibleMaximum(120));
        Assert.True(HeartRateZones.IsSensibleMaximum(230));
        Assert.False(HeartRateZones.IsSensibleMaximum(231));
    }

    [Fact]
    public void AMaximumOfZero_IsRefused()
        => Assert.Throws<ArgumentOutOfRangeException>(() => HeartRateZones.ZoneOf(120, 0));
}
