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

    [Fact]
    public void Complete_AveragesTheStrokesSeenLive_EachOnce_AndTheNextSegmentStartsAfresh()
    {
        StrokeMetrics first = new(1.40, 500, 850) { DriveTime = TimeSpan.FromSeconds(0.8), RecoveryTime = TimeSpan.FromSeconds(1.6), WorkJoules = 700 };
        StrokeMetrics second = new(1.44, 540, 950) { DriveTime = TimeSpan.FromSeconds(0.8), RecoveryTime = TimeSpan.FromSeconds(2.0), WorkJoules = 780 };
        ForceCurve curve = ForceCurve.TryFrom([4, 40, 110, 170, 190, 160, 110, 60, 20, 3])!;
        _recorder.Observe(Sample(watts: 250, heartRate: null, strokes: 1, dragFactor: 120) with { Stroke = first, ForceCurve = curve });
        _recorder.Observe(Sample(watts: 260, heartRate: null, strokes: 1, dragFactor: 120) with { Stroke = first, ForceCurve = curve });
        _recorder.Observe(Sample(watts: 270, heartRate: null, strokes: 2, dragFactor: 120) with { Stroke = second, ForceCurve = curve });

        StrokeTechnique technique = _recorder.Complete(s_measurement).Details.Technique!;
        _recorder.Observe(Sample(watts: 270, heartRate: null, strokes: 2, dragFactor: 120) with { Stroke = second, ForceCurve = curve });
        StrokeTechnique? next = _recorder.Complete(s_measurement).Details.Technique;

        Assert.Equal((2, 520.0, 950.0), (technique.Strokes, technique.AverageForceNewtons, technique.MaximumForceNewtons));
        Assert.Equal(StrokeTechnique.CurvePoints, technique.ForceCurve.Count);
        Assert.Null(next);
    }

    private static ErgSample Sample(int watts, int? heartRate, int strokes, int dragFactor)
    {
        return new ErgSample(TimeSpan.FromSeconds(30), Distance.FromMeters(120), 28, watts, heartRate) { StrokeCount = strokes, DragFactor = dragFactor };
    }
}
