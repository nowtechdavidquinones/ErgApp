using ErgApp.Application.Ergs;
using ErgApp.Domain.Measures;

namespace ErgApp.Application.Tests.Ergs;

public sealed class StrokeMetricsTests
{
    [Fact]
    public void ThePoundsOfThePm5_AreKeptAsNewtons_AndShownAsKilos()
    {
        StrokeMetrics stroke = StrokeMetrics.FromPounds(1.4, averageForcePounds: 100, peakForcePounds: 170)!;

        Assert.Equal(444.82, stroke.AverageForceNewtons, precision: 2);
        Assert.Equal(45.36, stroke.AverageForceKilos, precision: 2);
        Assert.Equal(77.11, stroke.PeakForceKilos, precision: 2);
    }

    [Fact]
    public void AStrokeWithNothingMeasured_IsNone()
        => Assert.Null(StrokeMetrics.FromPounds(0, 0, 0));

    [Fact]
    public void TheStrapsHeartRate_KeepsTheStroke()
    {
        StrokeMetrics stroke = new(1.4, 500, 850);
        ErgSample sample = new(TimeSpan.FromSeconds(30), Distance.FromMeters(120), 26, 210, null) { Stroke = stroke, StrokeCount = 13 };

        ErgSample withStrap = sample.WithHeartRate(150);

        Assert.Equal((150, 13), (withStrap.HeartRate!.Value, withStrap.StrokeCount!.Value));
        Assert.Same(stroke, withStrap.Stroke);
        Assert.Equal(150, withStrap.WithHeartRate(90).HeartRate);
    }
}
