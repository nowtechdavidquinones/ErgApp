using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5LiveSampleBuilderTests
{
    private static readonly Pm5GeneralStatus s_generalStatus = new(
        TimeSpan.FromSeconds(95.5),
        412.7,
        Pm5WorkoutType.FixedDistanceSplits,
        Pm5WorkoutState.WorkoutRow,
        Pm5RowingState.Active,
        Pm5StrokeState.Recovery,
        TotalWorkDistanceMeters: 0,
        DragFactor: 120);

    private static readonly Pm5AdditionalStatus s_additionalStatus = new(
        TimeSpan.FromSeconds(95.5),
        SpeedMetersPerSecond: 4.2,
        StrokeRate: 27,
        HeartRate: 148,
        CurrentPace: TimeSpan.FromSeconds(119),
        AveragePace: TimeSpan.FromSeconds(121),
        RestDistanceMeters: 0,
        RestTime: TimeSpan.Zero,
        Pm5ErgMachineType.StaticD);

    private static readonly Pm5AdditionalStrokeData s_strokeData = new(TimeSpan.FromSeconds(95.5), StrokePowerWatts: 215, StrokeCount: 41);

    [Fact]
    public void TheStrokeKeepsItsDriveAndRecoveryTimes_AndAWholeCurveTravelsWithTheSamples_WhileABrokenOneIsDropped()
    {
        Pm5LiveSampleBuilder builder = new();
        builder.Apply(s_generalStatus);
        builder.Apply(new Pm5StrokeData(TimeSpan.FromSeconds(95), 1.41, TimeSpan.FromSeconds(0.79), TimeSpan.FromSeconds(1.73), 190, 112, 701, 41));

        ErgSample withCurve = builder.Apply([4, 40, 110, 170, 190, 160, 110, 60, 20, 3])!;
        ErgSample? broken = builder.Apply([150, 170, 190, 160, 110, 60, 20, 3]);
        ErgSample later = builder.Apply(s_strokeData)!;

        Assert.Equal((TimeSpan.FromSeconds(0.79), TimeSpan.FromSeconds(1.73), 701.0), (withCurve.Stroke!.DriveTime, withCurve.Stroke.RecoveryTime, withCurve.Stroke.WorkJoules));
        Assert.Equal(10, withCurve.ForceCurve!.Points.Count);
        Assert.Null(broken);
        Assert.Same(withCurve.ForceCurve, later.ForceCurve);
    }

    [Fact]
    public void Apply_BeforeTheGeneralStatus_HasNoSample()
    {
        Pm5LiveSampleBuilder builder = new();

        Assert.Null(builder.Apply(s_additionalStatus));
        Assert.Null(builder.Apply(s_strokeData));
    }

    [Fact]
    public void Apply_WithOnlyTheGeneralStatus_HasTimeAndDistance()
    {
        ErgSample? sample = new Pm5LiveSampleBuilder().Apply(s_generalStatus);

        Assert.NotNull(sample);
        Assert.Equal(TimeSpan.FromSeconds(95.5), sample.ElapsedTime);
        Assert.Equal(Distance.FromMeters(412), sample.Distance);
        Assert.Equal(0, sample.StrokeRate);
        Assert.Equal(0, sample.Watts);
        Assert.Null(sample.HeartRate);
    }

    [Fact]
    public void Apply_CombinesTheLatestOfEveryMessage()
    {
        Pm5LiveSampleBuilder builder = new();
        builder.Apply(s_additionalStatus);
        builder.Apply(s_strokeData);

        ErgSample? sample = builder.Apply(s_generalStatus);

        Assert.NotNull(sample);
        Assert.Equal(27, sample.StrokeRate);
        Assert.Equal(215, sample.Watts);
        Assert.Equal(148, sample.HeartRate);
    }

    [Fact]
    public void Apply_ANewerMessage_ReplacesTheOlderOne()
    {
        Pm5LiveSampleBuilder builder = new();
        builder.Apply(s_generalStatus);
        builder.Apply(s_strokeData);

        ErgSample? sample = builder.Apply(s_strokeData with { StrokePowerWatts = 260 });

        Assert.Equal(260, sample?.Watts);
    }

    [Fact]
    public void Apply_TheStrokeData_AddsTheDriveLengthAndForce_WhenItMeasuredAny()
    {
        Pm5LiveSampleBuilder builder = new();
        builder.Apply(s_generalStatus);

        ErgSample? still = builder.Apply(new Pm5StrokeData(TimeSpan.FromSeconds(95.5), 0, TimeSpan.Zero, TimeSpan.Zero, 0, 0, 0, 0));
        ErgSample? pulled = builder.Apply(new Pm5StrokeData(TimeSpan.FromSeconds(96), 1.42, TimeSpan.FromSeconds(0.8), TimeSpan.FromSeconds(1.5), 220.5, 130, 450, 42));

        Assert.Null(still!.Stroke);
        Assert.Equal(1.42, pulled!.Stroke!.DriveLengthMeters, precision: 6);
        Assert.Equal(59, Math.Round(pulled.Stroke.AverageForceKilos));
        Assert.Equal(100, Math.Round(pulled.Stroke.PeakForceKilos));
    }
}
