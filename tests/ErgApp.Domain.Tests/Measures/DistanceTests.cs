using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Tests.Measures;

public sealed class DistanceTests
{
    [Fact]
    public void FromMeters_WithNegativeMeters_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Distance.FromMeters(-1));
    }

    [Fact]
    public void FromMeters_WithZero_EqualsZeroDistance()
    {
        Assert.Equal(Distance.Zero, Distance.FromMeters(0));
    }

    [Fact]
    public void Addition_SumsMeters()
    {
        Distance total = Distance.FromMeters(500) + Distance.FromMeters(750);

        Assert.Equal(Distance.FromMeters(1250), total);
    }

    [Fact]
    public void CompareTo_OrdersByMeters()
    {
        Distance shorter = Distance.FromMeters(500);
        Distance longer = Distance.FromMeters(1000);

        Assert.True(shorter.CompareTo(longer) < 0);
    }

    [Fact]
    public void ComparisonOperators_OrderByMeters()
    {
        Distance shorter = Distance.FromMeters(500);
        Distance longer = Distance.FromMeters(1000);

        Assert.True(shorter < longer);
        Assert.True(longer > shorter);
        Assert.True(shorter <= Distance.FromMeters(500));
        Assert.True(longer >= Distance.FromMeters(1000));
    }
}
