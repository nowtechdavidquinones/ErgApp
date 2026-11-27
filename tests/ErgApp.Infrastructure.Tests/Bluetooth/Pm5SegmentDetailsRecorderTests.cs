using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5SegmentDetailsRecorderTests
{
    private static readonly SegmentMeasurement s_measurement = new(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 25, 28, 200, null);

    private readonly Pm5SegmentDetailsRecorder _recorder = new();

    [Fact]
    public void Complete_KeepsTheLastStrokeCountAndTheTopPowerAndHeartRateSeenLive()
    {
        _recorder.Observe(Sample(watts: 250, heartRate: 150, strokes: 20, dragFactor: 120));
        _recorder.Observe(Sample(watts: 310, heartRate: 162, strokes: 41, dragFactor: 121));
        _recorder.Observe(Sample(watts: 280, heartRate: 158, strokes: 56, dragFactor: 121));

        SegmentDetails details = _recorder.Complete(s_measurement).Details;

        Assert.Equal(56, details.StrokeCount);
        Assert.Equal(310, details.MaximumWatts);
        Assert.Equal(162, details.MaximumHeartRate);
        Assert.Equal(121, details.DragFactor);
    }

    [Fact]
    public void Complete_WithoutHeartRateMonitor_LeavesTheHeartRateEmptyNotZero()
    {
        _recorder.Observe(Sample(watts: 250, heartRate: null, strokes: 20, dragFactor: 120));

        Assert.Null(_recorder.Complete(s_measurement).Details.MaximumHeartRate);
    }

    [Fact]
    public void Complete_PrefersWhatTheSummaryReports()
    {
        _recorder.Observe(Sample(watts: 250, heartRate: 150, strokes: 20, dragFactor: 120));
        byte[] payload = Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 12000, distanceTenths: 5000, averageStrokeRate: 28);
        payload[14] = 171;

        SegmentDetails details = _recorder.Complete(s_measurement, Pm5EndOfWorkoutSummary.Parse(payload)).Details;

        Assert.Equal(171, details.MaximumHeartRate);
        Assert.Equal(0x78, details.DragFactor);
    }

    [Fact]
    public void Complete_StartsAgainForTheNextSegment()
    {
        _recorder.Observe(Sample(watts: 250, heartRate: 150, strokes: 20, dragFactor: 120));
        _recorder.Complete(s_measurement);

        Assert.True(_recorder.Complete(s_measurement).Details.IsEmpty);
    }

    private static ErgSample Sample(int watts, int? heartRate, int strokes, int dragFactor)
    {
        return new ErgSample(TimeSpan.FromSeconds(30), Distance.FromMeters(120), 28, watts, heartRate) { StrokeCount = strokes, DragFactor = dragFactor };
    }
}
