using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed class Pm5LiveSampleBuilder
{
    private Pm5GeneralStatus? _generalStatus;
    private Pm5AdditionalStatus? _additionalStatus;
    private Pm5AdditionalStrokeData? _strokeData;
    private Pm5AdditionalStatus2? _additionalStatus2;
    private StrokeMetrics? _stroke;
    private ForceCurve? _forceCurve;

    public ErgSample? Apply(Pm5GeneralStatus generalStatus)
    {
        _generalStatus = generalStatus;
        return Build();
    }

    public ErgSample? Apply(Pm5AdditionalStatus additionalStatus)
    {
        _additionalStatus = additionalStatus;
        return Build();
    }

    public ErgSample? Apply(Pm5AdditionalStatus2 additionalStatus2)
    {
        _additionalStatus2 = additionalStatus2;
        return Build();
    }

    public ErgSample? Apply(Pm5AdditionalStrokeData strokeData)
    {
        _strokeData = strokeData;
        return Build();
    }

    public ErgSample? Apply(Pm5StrokeData stroke)
    {
        _stroke = StrokeMetrics.FromPounds(stroke.DriveLengthMeters, stroke.AverageDriveForcePounds, stroke.PeakDriveForcePounds) is StrokeMetrics measured
            ? measured with { DriveTime = stroke.DriveTime, RecoveryTime = stroke.RecoveryTime, WorkJoules = stroke.WorkPerStrokeJoules }
            : null;
        return Build();
    }

    /// <summary>A drive's whole force curve; a broken one (a lost message) is left out and the last good one stays.</summary>
    public ErgSample? Apply(IReadOnlyList<int> forceCurve)
    {
        if (ForceCurve.TryFrom(forceCurve) is not ForceCurve curve)
        {
            return null;
        }

        _forceCurve = curve;
        return Build();
    }

    private ErgSample? Build()
    {
        if (_generalStatus is null)
        {
            return null;
        }

        return new ErgSample(
            _generalStatus.ElapsedTime,
            Distance.FromMeters((int)Math.Floor(_generalStatus.DistanceMeters)),
            _additionalStatus?.StrokeRate ?? 0,
            _strokeData?.StrokePowerWatts ?? 0,
            _additionalStatus?.HeartRate,
            _additionalStatus?.SpeedMetersPerSecond,
            _additionalStatus2?.TotalCalories)
        {
            StrokeCount = _strokeData?.StrokeCount,
            DragFactor = _generalStatus.DragFactor > 0 ? _generalStatus.DragFactor : null,
            ProjectedTime = _strokeData?.ProjectedWorkTime is { Ticks: > 0 } projectedTime ? projectedTime : null,
            ProjectedDistanceMeters = _strokeData?.ProjectedWorkDistanceMeters is > 0 and int projectedDistance ? projectedDistance : null,
            Stroke = _stroke,
            ForceCurve = _forceCurve,
        };
    }
}
